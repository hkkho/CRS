"""Compare two matched depletion grids and both microscopic libraries."""
import argparse
import hashlib
import json
from pathlib import Path

from generate_iaea import IAEA_HASH, adapt
from generate import E6_HASH, PROCEDURES_HASH, deck, procedures, read_procedures
from export import BASE, FIELDS, parse
from kinf import average, crossing, reconstruct


DATA = Path(__file__).resolve().parents[2] / 'data/comparisons'
GRIDS = {14: 'bundle37.json', 32: 'depletion-study.json'}
END = 2064000 / (19.1 * 15)


def read_run(folder, original, steps, iaea):
    micro = 'IAEA69' if iaea else 'E6MLIB'
    expected = IAEA_HASH if iaea else E6_HASH
    if hashlib.sha256((folder / micro).read_bytes()).hexdigest() != expected:
        raise ValueError(f'{folder}: replaced library')
    for name, text in procedures(original, 1):
        if iaea and name == 'LIBRY.c2m':
            text = adapt(text)
        if (folder / name).read_text(encoding='latin1') != text:
            raise ValueError(f'{folder}: unexpected {name}')
    if (folder / 'cell.x2m').read_text() != deck(1, steps):
        raise ValueError(f'{folder}: wrong driver')
    if 'normal end of execution for dragon' not in (folder / 'log').read_text(errors='replace'):
        raise ValueError(f'{folder}: incomplete run')
    text = (folder / 'RESULT').read_text(encoding='ascii')
    rows = list(parse(text, energy_bounds=(1e7, 0.625, 9.99999975e-6)) if iaea else parse(text))
    if len(rows) != steps or rows[0][0] != 0 or abs(rows[-1][0] - 30000) > 0.2:
        raise ValueError(f'{folder}: unexpected burnup range')
    return [[float(f'{x:.9g}') for x in row] for row in rows]


def audit(rows):
    if any(a[0] >= b[0] for a, b in zip(rows, rows[1:])):
        raise ValueError('Unordered burnup grid')
    for row in rows:
        kinf, k = reconstruct(row)
        if max(abs(kinf - row[1]), abs(k - 1)) >= 1e-5:
            raise ValueError(f'Critical spectrum mismatch at {row[0]}')
    return dict(meanKInfinity=average(rows, END), crossing1045MWdPerT=crossing(rows, 1.045),
                crossing1040MWdPerT=crossing(rows, 1.04))


def export(root, directory):
    original = read_procedures(root / 'Dragon/data/CFC-CELL_proc')
    controls = {n: json.loads((DATA / name).read_bytes()) for n, name in GRIDS.items()}
    control = read_run(directory / 'control/1', original, 14, False)
    if control != controls[14]['branches']['reference']['rows']:
        raise ValueError('E6MLIB rerun differs from checked-in data')
    cases = {}
    for n, path, suffix in [(32, 'fine', ''), (14, 'iaea', '14')]:
        base = controls[n]
        if (base['columns'] != FIELDS or base['reference'] != BASE or
                base['e6mlibSha256'] != E6_HASH or base['proceduresSha256'] != PROCEDURES_HASH):
            raise ValueError('Incompatible reference')
        iaea = read_run(directory / path, original, n, True)
        e6 = base['branches']['reference']['rows']
        if len(e6) != n or any(abs(a[0] - b[0]) > 0.25 for a, b in zip(iaea, e6)):
            raise ValueError('Mismatched irradiation schedule')
        for label, name, low, rows in [('reference', 'IAEA69', 1e-5, iaea), ('control', 'E6MLIB', 2e-4, e6)]:
            cases[label + suffix] = dict(changes={}, library=name, energyBoundsEv=[1e7, 0.625, low],
                                         rows=rows, **audit(rows))
    return dict(source='DRAGON 5.1 CFC-CELL, IAEA69 and E6MLIB, natural UO2',
                revision=controls[32]['revision'], e6mlibSha256=E6_HASH, iaea69Sha256=IAEA_HASH,
                proceduresSha256=PROCEDURES_HASH,
                adaptedLibrySha256=hashlib.sha256(adapt(original['LIBRY.c2m']).encode('latin1')).hexdigest(),
                energyBoundsEv=[1e7, 0.625, 1e-5], reference=BASE, columns=FIELDS,
                meanToMWdPerT=END, branches=cases)


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('root', type=Path)
    parser.add_argument('directory', type=Path)
    parser.add_argument('output', type=Path)
    args = parser.parse_args()
    data = export(args.root, args.directory)
    for label, case in data['branches'].items():
        print(label, case['meanKInfinity'], case['crossing1045MWdPerT'], case['crossing1040MWdPerT'])
    args.output.write_text(json.dumps(data, allow_nan=False, separators=(',', ':')) + '\n')
