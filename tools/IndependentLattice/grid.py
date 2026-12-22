"""Generate the 32-point IAEA69 temperature and density grid in DRAGON."""
import argparse
from concurrent.futures import ThreadPoolExecutor
import hashlib
import json
import math
from pathlib import Path
from shutil import copyfile
import subprocess

from compare import DATA, IAEA_HASH, PROCEDURES_HASH, adapt, audit, deck, procedures, read_procedures, read_run
from kinf import reconstruct
from lookup import lookup
from export import BASE, BRANCHES, FIELDS, parse

PERTURBATIONS = (2, 3, 10, 11, 22, 23, 24, 25)


def reference_data(original, reference):
    rows = read_run(reference, original, 32, True)
    baseline = json.loads((DATA / 'independent-lattice.json').read_bytes())
    if (rows != baseline['branches']['reference']['rows'] or baseline['reference'] != BASE
            or baseline['columns'] != FIELDS or baseline['iaea69Sha256'] != IAEA_HASH
            or hashlib.sha256((reference / 'LIBRY.c2m').read_bytes()).hexdigest() != baseline['adaptedLibrySha256']):
        raise ValueError('Reference differs from independent lattice benchmark')
    return rows


def inputs(original, case):
    for name, text in procedures(original, case):
        yield name, adapt(text) if name == 'LIBRY.c2m' else text
    yield 'cell.x2m', deck(case, 32)


def run(root, reference, output, workers, cases=PERTURBATIONS):
    original = read_procedures(root / 'Dragon/data/CFC-CELL_proc')
    reference_data(original, reference)
    output.mkdir(parents=True)

    def solve(case):
        folder = output / str(case)
        folder.mkdir()
        for name, text in inputs(original, case):
            (folder / name).write_text(text, encoding='latin1')
        for filename in ('EFILE', 'BFILE', 'IAEA69'):
            copyfile(reference / filename, folder / filename)
        with (folder / 'log').open('wb') as log:
            subprocess.run([root / 'Dragon/src/Dragon'], input=deck(case, 32).encode(), cwd=folder,
                           stdout=log, stderr=subprocess.STDOUT, check=True)
        print('Completed', case, flush=True)

    with ThreadPoolExecutor(max_workers=workers) as pool:
        list(pool.map(solve, cases))


def check_state(log, changes):
    """Read the actual LIBRY parameters echoed by CLE-2000."""
    lines = log.splitlines()
    start = next(i for i, line in enumerate(lines) if line.startswith('>|PARAMETERS USED SUITE'))
    def values(i):
        return [float(v) for v in lines[start+i].split('|')[1].split()]
    actual = (*values(1)[:2], *(v * 1000 for v in values(2)[:2]), *values(3)[:3])
    state = BASE | changes
    keys = ('coolantPurityWtPct', 'moderatorPurityWtPct', 'coolantKgM3', 'moderatorKgM3',
            'coolantK', 'moderatorK', 'fuelK')
    if len(actual) != len(keys) or any(not math.isclose(v, state[k], rel_tol=1e-6)
                                       for v, k in zip(actual, keys)):
        raise ValueError(f'Wrong transport coordinates {actual} for {changes}')


def export(root, reference, output, case_ids=PERTURBATIONS):
    original = read_procedures(root / 'Dragon/data/CFC-CELL_proc')
    ref = reference_data(original, reference)
    check_state((reference / 'log').read_text(errors='replace'), {})
    audit(ref)
    cases = {'reference': dict(changes={}, rows=ref)}
    def digest(path):
        return hashlib.sha256(path.read_bytes()).hexdigest()
    hashes = {f: digest(reference / f) for f in ('EFILE', 'BFILE', 'IAEA69')}
    for case in case_ids:
        name, changes = BRANCHES[case - 1]
        folder = output / str(case)
        for filename, expected in inputs(original, case):
            if (folder / filename).read_text(encoding='latin1') != expected:
                raise ValueError(f'Unexpected {filename} for {name}')
        if any(digest(folder / f) != value for f, value in hashes.items()):
            raise ValueError(f'Inconsistent library or fuel inventory for {name}')
        log = (folder / 'log').read_text(errors='replace')
        if 'normal end of execution for dragon' not in log:
            raise ValueError(f'Incomplete run for {name}')
        check_state(log, changes)
        raw = (folder / 'RESULT').read_text(encoding='ascii')
        parsed = parse(raw, energy_bounds=(1e7, 0.625, 9.99999975e-6))
        rows = [[float(f'{x:.9g}') for x in row] for row in parsed]
        if len(rows) != len(ref) or any(row[0] != base[0] or row[15:] != base[15:]
                                       for row, base in zip(rows, ref)):
            raise ValueError(f'Mismatched irradiation or inventory in {name}')
        if any(rows == prev['rows'] for prev in cases.values()):
            raise ValueError(f'Inactive feedback branch {name}')
        for row in rows:
            kinf, k = reconstruct(row)
            if max(abs(kinf-row[1]), abs(k-1)) > 1e-5:
                raise ValueError(f'Critical spectrum mismatch {name} {row[0]}')
        cases[name] = dict(changes=changes, rows=rows)
    return dict(source='DRAGON 5.1 CFC-CELL, IAEA69, 37-element natural UO2',
                revision='d918abcd1d258e9841f1cb10d3d190d98325a762',
                iaea69Sha256=IAEA_HASH, proceduresSha256=PROCEDURES_HASH,
                adaptedLibrySha256=digest(reference / 'LIBRY.c2m'),
                energyBoundsEv=[1e7, 0.625, 1e-5], reference=BASE, columns=FIELDS,
                branches=cases, holdout=None)


def validate_holdout(grid, holdout):
    """Pointwise interpolation errors for the separate transport calculation."""
    residuals = {key: [] for key in FIELDS[1:13]}
    for row in holdout['rows']:
        estimate = lookup(grid, row[0], **holdout['changes'])
        for i, key in enumerate(FIELDS[1:13], 1):
            residuals[key].append((abs(estimate[key] - row[i]), abs(row[i])))
    # Buckling can pass through zero. Only compare relative reaction and diffusion errors.
    return dict(maxAbsolute={k: max(x for x, _ in pairs) for k, pairs in residuals.items()},
                maxRelative={k: max(x/y for x, y in residuals[k]) for k in FIELDS[3:13]})


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('root', type=Path)
    parser.add_argument('reference', type=Path)
    parser.add_argument('output', type=Path)
    parser.add_argument('--workers', type=int, choices=range(1, 9), default=8)
    parser.add_argument('--export', type=Path, help='Audit completed runs and write a JSON grid')
    parser.add_argument('--holdout', action='store_true', help='Run only independent case 30')
    args = parser.parse_args()
    cases = (30,) if args.holdout else PERTURBATIONS
    if args.export:
        grid = export(args.root.resolve(), args.reference, args.output, cases)
        if args.holdout:
            study = json.loads((DATA / 'iaea-study.json').read_bytes())
            if grid['branches']['reference'] != study['branches']['reference']:
                raise ValueError('Holdout and grid must share the same reference history')
            grid['holdout'] = grid.pop('branches')['holdout']
            grid['errors'] = validate_holdout(study, grid['holdout'])
        text = json.dumps(grid, allow_nan=False, separators=(',', ':')).replace('],[', '],\n[')
        args.export.write_bytes((text + '\n').encode())
    else:
        run(args.root.resolve(), args.reference, args.output, args.workers, cases)
