"""Write the signed whole-supercell differences used for the offline device model."""
import argparse
import csv
import json
from pathlib import Path

PAIRS = (
    ('emptyZoneAssembly', 'zoneEmpty', 'bare'),
    ('zoneWater', 'zoneFull', 'zoneEmpty'),
    ('adjusterGuide', 'adjusterEmpty', 'adjusterBare'),
    ('innerSteel', 'adjusterInner', 'adjusterEmpty'),
    ('outerSteel', 'adjusterOuter', 'adjusterEmpty'),
)
ROOT = Path(__file__).resolve().parents[2] / 'data/comparisons'


def write_increments(states, output):
    fields = list(states['bare'])
    writer = csv.writer(output, lineterminator='\n')
    writer.writerow(['increment', 'positiveState', 'negativeState', *fields])
    for name, plus, minus in PAIRS:
        writer.writerow([name, plus, minus, *(
            format(states[plus][key] - states[minus][key], '.12g') for key in fields)])


def interpolation_errors(lower, measured, upper):
    samples = (lower, measured, upper)
    for key in ('revision', 'e6mlibSha256', 'powerMWPerT', 'tracking', 'energyBoundsEv', 'supportM'):
        if any(sample[key] != lower[key] for sample in samples):
            raise ValueError(f'Mismatched device provenance or geometry: {key}')
    left, point, right = (sample['burnupMWdPerT'] for sample in samples)
    if not left < point < right:
        raise ValueError('Held-out exposure must be strictly between the endpoints')
    weight = (point - left) / (right - left)
    fields = list(lower['states']['bare'])
    errors = {}
    for name, plus, minus in PAIRS:
        errors[name] = {}
        for field in fields:
            a, b, c = (sample['states'][plus][field] - sample['states'][minus][field] for sample in samples)
            errors[name][field] = (a + weight * (c - a)) - b
    return errors


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--holdout', nargs=3, type=Path, metavar=('LOWER', 'MEASURED', 'UPPER'))
    args = parser.parse_args()
    if args.holdout:
        print(json.dumps(interpolation_errors(*(json.loads(path.read_bytes()) for path in args.holdout)), indent=2))
    else:
        data = json.loads((ROOT / 'device-supercell.json').read_bytes())
        with (ROOT / 'device-increments.csv').open('w', encoding='utf-8', newline='') as output:
            write_increments(data['states'], output)
