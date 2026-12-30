"""Read the DRAGON ASCII L_EDIT from each branch and export the two-group MACROLIB."""
import argparse
import hashlib
import json
import math
from pathlib import Path
import re

from generate import CREEP, E6_HASH, HISTORIES, PROCEDURES_HASH, deck, procedures, read_procedures

BASE = dict(fuelK=960.15, coolantK=562.15, moderatorK=346.15,
            coolantKgM3=806.4, moderatorKgM3=1082.88,
            coolantPurityWtPct=98.6938, moderatorPurityWtPct=99.966,
            boronPpm=0, gadoliniumPpm=0, powerMWPerT=31.9713, tubeCreepPct=0)
BRANCHES = [
    ('reference', {}),
    ('hotFuel', dict(fuelK=2073.15)), ('coldFuel', dict(fuelK=303.15)),
    ('hotCoolant', dict(coolantK=1023.15)), ('coldCoolant', dict(coolantK=303.15)),
    ('hotModerator', dict(moderatorK=364.15)), ('coldModerator', dict(moderatorK=303.15)),
    ('denseCoolant', dict(coolantKgM3=1209.6)), ('diluteCoolant', dict(coolantKgM3=0.008064)),
    ('denseModerator', dict(moderatorKgM3=1191.168)), ('diluteModerator', dict(moderatorKgM3=758.016)),
    ('moderatorBoron', dict(boronPpm=15)), ('moderatorPurity', dict(moderatorPurityWtPct=99.48)),
    ('withoutXe135', dict(removed='Xe135')), ('withoutSm149', dict(removed='Sm149')),
    ('withoutNp239', dict(removed='Np239')),
    ('hotFuelDiluteCoolant', dict(fuelK=2073.15, coolantKgM3=0.008064)),
    ('hotDiluteCoolant', dict(coolantK=1023.15, coolantKgM3=0.008064)),
    ('highPower', dict(powerMWPerT=49.3866)), ('intermediatePower', dict(powerMWPerT=27.2926)),
    ('lowPower', dict(powerMWPerT=3.4656)),
    ('coldFuelDiluteModerator', dict(fuelK=303.15, moderatorKgM3=758.016)),
    ('coldFuelDenseModerator', dict(fuelK=303.15, moderatorKgM3=1191.168)),
    ('hotFuelDiluteModerator', dict(fuelK=2073.15, moderatorKgM3=758.016)),
    ('hotFuelDenseModerator', dict(fuelK=2073.15, moderatorKgM3=1191.168)),
    ('coolantPurity', dict(coolantPurityWtPct=99.5)),
    ('moderatorGadolinium', dict(gadoliniumPpm=1)),
    ('moderateCreep', dict(tubeCreepPct=CREEP[28])),
    ('highCreep', dict(tubeCreepPct=CREEP[29])),
    ('holdout', dict(fuelK=1100, moderatorKgM3=1060)),
]
FIELDS = ['burnupMWdPerT', 'kInfinity', 'bucklingPerM2',
          'diffusionFastM', 'diffusionThermalM', 'absorptionFastPerM', 'absorptionThermalPerM',
          'fissionFastPerM', 'fissionThermalPerM', 'nuFissionFastPerM', 'nuFissionThermalPerM',
          'downscatterPerM', 'upscatterPerM', 'chiFast', 'chiThermal',
          'xe135PerM3', 'sm149PerM3', 'np239PerM3']
HEADER = re.compile(r'^-> +1 +12 +0 +-1 +<- *\nREF-CASE(\d{4}) *$', re.M)


def vector(lines, field, size=1):
    pos = lines.index(field)
    data = [float(x) for x in lines[pos + 1].split()]
    if len(data) != size or not all(map(math.isfinite, data)):
        raise ValueError(f'Invalid {field}')
    return data


def inventory(block):
    # LCM packs 12-character isotope names across fixed-width 80-character lines.
    names = block.split('\nISOTOPESUSED ', 1)[1].split('\n->', 1)[0].splitlines()
    values = block.split('\nISOTOPESDENS ', 1)[1].split('\n->', 1)[0].split()
    count = len(values)
    packed = ''.join(names[1 + math.ceil(3 * count / 8):])
    if len(packed) != 12 * count:
        raise ValueError('Inconsistent isotope record sizes')
    mapping = {packed[i:i+8].strip(): float(values[i//12]) for i in range(0, len(packed), 12)}
    return [mapping[x] * 1e30 for x in ('XE5', 'SM9', 'NP9')]


def parse(text, *, energy_bounds=(1e7, 0.625, 1.99999995e-4)):
    parts = HEADER.split(text)
    for n in range(1, len(parts), 2):
        block = parts[n+1]
        lines = [line.strip() for line in block.split('\nDEPL-CHAIN ', 1)[0].splitlines()]
        if int(parts[n]) != (n+1)//2 or lines[2] != 'MACROLIB':
            raise ValueError('Missing or unordered MACROLIB')
        energy = vector(lines, 'ENERGY', 3)
        if tuple(energy) != tuple(energy_bounds):
            raise ValueError(f'Unexpected group structure {energy}')
        groups = []
        for group in (1, 2):
            start = next(i for i, line in enumerate(lines) if line.endswith(f'<-   {group:08}'))
            g = lines[start:lines.index('IPOS01', start)]
            if [vector(g, key)[0] for key in ('NJJS00', 'IJJS00', 'IPOS00')] != [2, 2, 1]:
                raise ValueError('Unexpected scattering layout')
            groups.append(g)
        def pair(key, scale=1.0):
            return [vector(g, key)[0] * scale for g in groups]
        # Destination groups in increasing order, source groups in descending order.
        up, within_fast = vector(groups[0], 'SCAT00', 2)
        within_thermal, down = vector(groups[1], 'SCAT00', 2)
        for scatter, total, absorption, outgoing in zip(pair('SIGS00'), pair('NTOT0'),
                pair('ABS'), [within_fast + down, within_thermal + up]):
            if max(abs(scatter - outgoing), abs(total - scatter - absorption)) > 2e-6:
                raise ValueError('Scattering or absorption balance failure')
        row = [vector(lines, 'TIMESTAMP', 3)[1], vector(lines, 'K-INFINITY')[0],
               vector(lines, 'B2  B1HOM')[0] * 1e4,
               *pair('DIFF', 0.01), *pair('ABS', 100), *pair('NFTOT', 100),
               *pair('NUSIGF', 100), down * 100, up * 100, *pair('CHI'), *inventory(block)]
        if (not all(map(math.isfinite, row)) or min(row[3:12]) <= 0 or min(row[12:]) < 0
                or abs(sum(row[13:15])-1) > 1e-6 or row[1] <= 0):
            raise ValueError(f'Invalid coefficients {row}')
        yield row


# Nine reference fuel-temperature/moderator-density points and three
# independent power histories for the offline time-average audit.
CYCLE_GRID = {1, 2, 3, 10, 11, 19, 20, 21, 22, 23, 24, 25}


def matched_results(data, root, cases, steps):
    """Read a pinned reference history and selected perturbations at its exposure knots."""
    original = read_procedures(data / 'CFC-CELL_proc')
    results = {}
    for case in (1, *cases):
        work = root / str(case)
        if (hashlib.sha256((work / 'E6MLIB').read_bytes()).hexdigest() != E6_HASH
                or (work / 'cell.x2m').read_text() != deck(case, steps)
                or 'normal end of execution for dragon' not in (work / 'log').read_text(errors='replace')
                or any((work / name).read_text(encoding='latin1') != expected
                       for name, expected in procedures(original, case))):
            raise ValueError(f'Unexpected DRAGON inputs or termination in case {case}')
        if case != 1 and any((work / name).read_bytes() != (root / '1' / name).read_bytes()
                             for name in ('BFILE', 'EFILE')):
            raise ValueError(f'Case {case} must use the reference history')
        path = work / 'RESULT'
        rows = list(parse(path.read_text(encoding='ascii')))
        if len(rows) != steps or (case != 1 and [row[0] for row in rows] != [row[0] for row in results[1][1]]):
            raise ValueError(f'Case {case} has unexpected exposure knots')
        results[case] = (path, rows)
    return results


def export(root, original, cycle_grid=False):
    cases = {}
    for index, (name, coordinates) in enumerate(BRANCHES, 1):
        if cycle_grid and index not in CYCLE_GRID:
            continue
        folder = root / str(index)
        for filename, expected in procedures(original, index):
            if (folder / filename).read_text(encoding='latin1') != expected:
                raise ValueError(f'Unexpected procedure {filename} for {name}')
        if hashlib.sha256((folder / 'E6MLIB').read_bytes()).hexdigest() != E6_HASH:
            raise ValueError(f'Wrong microscopic data for {name}')
        if index not in HISTORIES:
            for checkpoint in ('EFILE', 'BFILE'):
                if (folder / checkpoint).read_bytes() != (root / '1' / checkpoint).read_bytes():
                    raise ValueError(f'Inconsistent reference history for {name}')
        if 'normal end of execution for dragon' not in (folder / 'log').read_text(errors='replace'):
            raise ValueError(f'Incomplete calculation {name}')
        rows = list(parse((folder / 'RESULT').read_text(encoding='ascii')))
        burn = [row[0] for row in rows]
        if len(rows) < 3 or burn[0] != 0 or any(x >= y for x, y in zip(burn, burn[1:])):
            raise ValueError(f'Invalid burnup grid {name}')
        if (folder / 'cell.x2m').read_text() != deck(index, len(rows)):
            raise ValueError(f'Incorrect run or truncated output for {name}')
        if index > 1:
            ref = cases['reference']['rows']
            if len(rows) != len(ref) or (index not in HISTORIES and burn != [r[0] for r in ref]):
                raise ValueError(f'Unexpected exposure grid {name}')
            if all(r[3:13] == s[3:13] for r, s in zip(rows, ref)):
                raise ValueError(f'Inactive branch {name}')
            if 'removed' in coordinates:
                column = FIELDS.index(coordinates['removed'].lower() + 'PerM3')
                if any(r[column] > 1e12 for r in rows):
                    raise ValueError(f'Poison still present in {name}')
        # DRAGON supplies nine significant figures in the ASCII record.
        cases[name] = dict(changes=coordinates, rows=[[float(f'{x:.9g}') for x in r] for r in rows])
    holdout = None if cycle_grid else cases.pop('holdout')
    return dict(source='DRAGON 5.1 CFC-CELL, E6MLIB, 37-element natural UO2',
                revision='d918abcd1d258e9841f1cb10d3d190d98325a762',
                e6mlibSha256=E6_HASH, proceduresSha256=PROCEDURES_HASH, energyBoundsEv=[1e7, 0.625, 0.0002],
                reference=BASE, columns=FIELDS, branches=cases, holdout=holdout)


if __name__ == '__main__':
    cli = argparse.ArgumentParser(description=__doc__)
    cli.add_argument('data', type=Path, help='DRAGON data directory')
    cli.add_argument('root', type=Path)
    cli.add_argument('output', type=Path)
    cli.add_argument('--cycle-grid', action='store_true',
                     help='Export only the offline time-average grid and power histories')
    args = cli.parse_args()
    library = export(args.root, read_procedures(args.data / 'CFC-CELL_proc'), args.cycle_grid)
    result = json.dumps(library, allow_nan=False, separators=(',', ':')).replace('],[', '],\n[')
    result = result.replace('}},', '}},\n').replace(']]},', ']]},\n')
    args.output.write_bytes((result + '\n').encode())
    print(len(library['branches']), 'branches', hashlib.sha256(args.output.read_bytes()).hexdigest())
