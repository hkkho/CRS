"""Validate two-group EDI macrolibs and export the absolute states, in SI units."""
import argparse
import hashlib
import json
import math
from pathlib import Path
from generate import STATES, SUPPORT, LIB_HASH, SOURCE_HASH


def vector(lines, name, size=1):
    values = [float(x) for x in lines[lines.index(name) + 1].split()]
    if len(values) != size or not all(map(math.isfinite, values)):
        raise ValueError(name)
    return values


def extract(path):
    lines = [x.strip() for x in path.read_text(encoding='latin1').splitlines()]
    lines = lines[lines.index('MACROLIB'):]
    energy = vector(lines, 'ENERGY', 3)
    groups = []
    for n in (1, 2):
        start = next(i for i, line in enumerate(lines) if line.endswith(f'<-   {n:08}'))
        g = lines[start:lines.index('IPOS01', start)]
        if [vector(g, key)[0] for key in ('NJJS00', 'IJJS00', 'IPOS00')] != [2, 2, 1]:
            raise ValueError('Unexpected scatter indices')
        groups.append(g)
    up, ff = vector(groups[0], 'SCAT00', 2)
    tt, down = vector(groups[1], 'SCAT00', 2)
    result = {}
    for g, group, scatter in zip(groups, ('Fast', 'Thermal'), (ff + down, tt + up)):
        result['diffusion' + group + 'M'] = 0.01 / (3 * (vector(g, 'NTOT0')[0] - vector(g, 'TRANC')[0]))
        for label, name, scale in [('ABS', 'absorption', 100),
                                    ('NFTOT', 'fission', 100), ('NUSIGF', 'nuFission', 100)]:
            result[name + group + 'PerM'] = vector(g, label)[0] * scale
        if abs(vector(g, 'NTOT0')[0] - vector(g, 'ABS')[0] - scatter) > 2e-6:
            raise ValueError('Reaction balance')
    result.update(upscatterPerM=100 * up, downscatterPerM=100 * down)
    if min(result.values()) <= 0:
        raise ValueError('Non-positive coefficient')
    return energy, result


E6_HASH = 'efe9d674bb051b07249fb60a07fb301ad0b64395da1c84db8d416246f7471a38'


def export(work, matched=False, iaea=False):
    if iaea and not matched:
        raise ValueError('--iaea requires --matched')
    library, digest = ('E6MLIB', E6_HASH) if matched and not iaea else ('IAEA69', LIB_HASH)
    timestamps, inventories = set(), set()
    states, eigenvalues, result_hashes = {}, {}, {}
    tracking = set()
    for state in STATES:
        path = work / state / 'RESULT'
        if hashlib.sha256((path.parent / library).read_bytes()).hexdigest() != digest:
            raise ValueError('Unexpected microscopic library')
        tracking.update(line.strip() for line in (path.parent / 'case.x2m').read_text().splitlines()
                        if line.startswith('EVALUATE NbAngles Density'))
        log = (path.parent / 'log').read_text(errors='replace')
        if 'normal end of execution for dragon' not in log or 'EXTERNAL CONVERGENCE          REACHED' not in log:
            raise ValueError(f'{state} incomplete')
        energy, states[state] = extract(path)
        if energy != [1e7, 0.625, 1.99999995e-4 if library == "E6MLIB" else 9.99999975e-6]:
            raise ValueError('Unexpected energy bounds')
        lines = [x.strip() for x in path.read_text(encoding='latin1').splitlines()]
        if matched:
            timestamps.add(tuple(vector(lines, 'TIMESTAMP', 3)))
            inventories.add(hashlib.sha256((path.parent / 'INVENTORY').read_bytes()).hexdigest())
        eigenvalues[state] = vector(lines, 'K-EFFECTIVE')[0]
        if not math.isclose(vector(lines, 'VOLUME')[0], math.prod(SUPPORT) * 1e6, rel_tol=1e-5):
            raise ValueError('Unexpected volume')
        result_hashes[state] = hashlib.sha256(path.read_bytes()).hexdigest()
        cell = states[state]
        a, b, u, v, f, g = [cell[name + 'PerM'] for name in
                            ('absorptionFast', 'absorptionThermal', 'downscatter', 'upscatter',
                             'nuFissionFast', 'nuFissionThermal')]
        k = (f * (b + v) + g * u) / (a * b + a * v + b * u)
        if abs(k - eigenvalues[state]) > 1e-4:
            raise ValueError(f'Inconsistent homogeneous k for {state}')
    if len(tracking) != 1:
        raise ValueError('All cases must share one tracking setup')
    if matched:
        if len(timestamps) != 1 or len(inventories) != 1:
            raise ValueError('Device states must share a depletion checkpoint')
        time, burnup, _ = timestamps.pop()
        endpoints = (0, 3600) if iaea else (0, 3600, 5400, 7200, 12000)
        if min(abs(burnup - endpoint) for endpoint in endpoints) > 0.1:
            raise ValueError('Unexpected history endpoint')
        return dict(source=f'DRAGON 5.1.0 CFC-CELL {library} + RegtestLZC_mccg geometry',
                    revision='d918abcd1d258e9841f1cb10d3d190d98325a762',
                    **{library.lower() + 'Sha256': digest}, inventorySha256=inventories.pop(), burnupMWdPerT=burnup,
                    powerMWPerT=31.9713, tracking=tracking.pop(), energyBoundsEv=[1e7, 0.625, 1e-5 if iaea else 0.0002],
                    supportM=SUPPORT, states=states, kEffective=eigenvalues, resultSha256=result_hashes)
    return dict(source='DRAGON 5.1.0 RegtestLZC_mccg, fresh IAEA69',
                revision='d918abcd1d258e9841f1cb10d3d190d98325a762',
                proceduresSha256=SOURCE_HASH, iaea69Sha256=LIB_HASH,
                tracking=tracking.pop(), energyBoundsEv=[1e7, 0.625, 1e-5], supportM=SUPPORT, states=states,
                kEffective=eigenvalues, resultSha256=result_hashes)


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('work', type=Path)
    parser.add_argument('output', type=Path)
    parser.add_argument('--matched', action='store_true')
    parser.add_argument('--iaea', action='store_true')
    args = parser.parse_args()
    args.output.write_text(json.dumps(export(args.work, args.matched, args.iaea), indent=2) + '\n')
