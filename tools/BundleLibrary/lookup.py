"""Interpolate only complete rectangles of the sparse two-group library."""
import argparse
from bisect import bisect_left
from itertools import product
import json
import math
from pathlib import Path


def bracket(points, value):
    if not math.isfinite(value) or not points[0] <= value <= points[-1]:
        raise ValueError(f'{value} outside [{points[0]}, {points[-1]}]')
    end = bisect_left(points, value)
    if points[end] == value:
        return [(value, 1.)]
    left, right = points[end-1:end+1]
    fraction = (value-left) / (right-left)
    return [(left, 1-fraction), (right, fraction)]


def lookup(library, burnup, **changes):
    reference = library['reference']
    unknown = changes.keys() - reference.keys() - {'removed'}
    if unknown:
        raise ValueError(f'Unknown axes {unknown}')
    removed = changes.pop('removed', None)
    fields = sorted(k for k, v in changes.items() if reference[k] != v)
    samples = {}
    for case in library['branches'].values():
        state = case['changes']
        if state.get('removed') != removed or state.keys() - set(fields) - {'removed'}:
            continue
        point = tuple(state.get(k, reference[k]) for k in fields)
        if point in samples:
            raise ValueError(f'Duplicate point {point}')
        samples[point] = case['rows']
    if not samples:
        raise ValueError('No such isotope branch')
    axes = [bracket(sorted({p[i] for p in samples}), changes[k]) for i, k in enumerate(fields)]
    weighted = []
    for corner in product(*axes):
        point = tuple(item[0] for item in corner)
        if point not in samples:
            raise ValueError(f'Uncalculated joint perturbation {dict(zip(fields, point))}')
        factor = math.prod(item[1] for item in corner)
        rows = {row[0]: row for row in samples[point]}
        for knot, weight in bracket(sorted(rows), burnup):
            weighted.append((factor * weight, rows[knot]))
    return {key: math.fsum(w * row[i] for w, row in weighted)
            for i, key in enumerate(library['columns'])}


def errors(library):
    test = library['holdout']
    residuals = {key: [] for key in library['columns'][1:13]}
    for row in test['rows']:
        prediction = lookup(library, row[0], **test['changes'])
        for field, value in zip(library['columns'], row):
            if field in residuals:
                residuals[field].append(abs(prediction[field] - value))
    return {k: max(v) for k, v in residuals.items()}


if __name__ == '__main__':
    cli = argparse.ArgumentParser(description=__doc__)
    cli.add_argument('library', type=Path)
    cli.add_argument('burnup', type=float, nargs='?', help='MWd/tHM. Omit to check the holdout')
    cli.add_argument('state', type=json.loads, nargs='?', default={})
    args = cli.parse_args()
    data = json.loads(args.library.read_bytes())
    print(json.dumps(errors(data) if args.burnup is None else lookup(data, args.burnup, **args.state),
                     indent=2))
