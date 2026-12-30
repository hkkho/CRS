"""Export the matched DRAGON coolant grid and check cell-level feedback approximations."""
import argparse
import hashlib
import json
import math
from pathlib import Path
import re

from export import BASE, FIELDS, matched_results
from generate import COOLANT_STUDY, E6_HASH, PROCEDURES_HASH
from kinf import reconstruct


def verify_material_state(log, fuel, temperature, density):
    parameters = re.findall(r'^>\|PARAMETERS USED SUITE[^\n]*\n>\|[^\n]*\n>\|([^|]+)\|[^\n]*\n>\|([^|]+)\|', log, re.M)
    if not parameters:
        raise ValueError('DRAGON did not report its material inputs')
    for density_line, temperature_line in parameters:
        coolant_density, moderator_density, *_ = map(float, density_line.split())
        coolant_temperature, moderator_temperature, fuel_temperature, *_ = map(float, temperature_line.split())
        actual = (fuel_temperature, coolant_temperature, coolant_density, moderator_temperature, moderator_density)
        expected = (fuel, temperature, density, BASE['moderatorK'], BASE['moderatorKgM3'] / 1000)
        if not all(math.isclose(a, b, rel_tol=1e-7) for a, b in zip(actual, expected)):
            raise ValueError(f'DRAGON reported material inputs {actual}, expected {expected}')


def diagnostics(rows):
    base, cold_dense, cold_light, warm_dense, warm_light, hot_fuel, hot_warm_light = rows
    _, _, cold, dense = COOLANT_STUDY[31]
    _, _, warm, light = COOLANT_STUDY[34]
    temperature = (BASE['coolantK'] - cold) / (warm - cold)
    density = (BASE['coolantKgM3'] / 1000 - light) / (dense - light)
    weights = ((1 - temperature) * density, (1 - temperature) * (1 - density),
               temperature * density, temperature * (1 - density))

    def rho_mk(row):
        return 1000 * (1 - 1 / row[1])

    corners = (cold_dense, cold_light, warm_dense, warm_light)
    reference, inlet, outlet, fuel, joint = map(rho_mk, (base, cold_dense, warm_light, hot_fuel, hot_warm_light))
    return dict(burnupMWdPerT=base[0], outletMinusInletMk=outlet - inlet,
                coolantAtNominalFuelMk=outlet - reference, fuelAtNominalCoolantMk=fuel - reference,
                jointMinusReferenceMk=joint - reference,
                jointMinusAdditiveMk=joint - fuel - outlet + reference,
                nominalCoolantInterpolationErrorMk=sum(w * rho_mk(row) for w, row in zip(weights, corners)) - reference,
                nominalCoolantCoefficientRelativeError={FIELDS[g]: sum(w * row[g] for w, row in zip(weights, corners)) / base[g] - 1
                                                        for g in range(3, 13)})


def export(data, root, steps):
    results = matched_results(data, root, tuple(COOLANT_STUDY), steps)
    reference = results[1][1]
    cases = {1: ('reference', BASE['fuelK'], BASE['coolantK'], BASE['coolantKgM3'] / 1000), **COOLANT_STUDY}
    branches = {}
    for case, (name, fuel, temperature, density) in cases.items():
        path, rows = results[case]
        verify_material_state((path.parent / 'log').read_text(errors='replace'), fuel, temperature, density)
        if case != 1 and all(a[3:13] == b[3:13] for a, b in zip(reference, rows)):
            raise ValueError(f'Inactive coolant case {name}')
        for base, row in zip(reference, rows):
            kinf, k = reconstruct(row)
            if abs(kinf - row[1]) > 1e-5 or abs(k - 1) > 1e-5:
                raise ValueError(f'B1 balance failed for {name} at {row[0]}')
            if any(not math.isclose(a, b, rel_tol=5e-5, abs_tol=1e12) for a, b in zip(base[15:], row[15:])):
                raise ValueError(f'Expected frozen poison inventory for {name} at {row[0]}')
        branches[name] = dict(fuelK=fuel, coolantK=temperature, coolantKgM3=round(density * 1000, 6),
                              resultSha256=hashlib.sha256(path.read_bytes()).hexdigest(), rows=rows)
    return dict(source='DRAGON 5.1 CFC-CELL coolant feedback audit, E6MLIB',
                revision='d918abcd1d258e9841f1cb10d3d190d98325a762', e6mlibSha256=E6_HASH,
                proceduresSha256=PROCEDURES_HASH, energyBoundsEv=[1e7, 0.625, 0.0002],
                reference=BASE, columns=FIELDS, branches=branches,
                diagnostics=[diagnostics(rows) for rows in zip(*(branch['rows'] for branch in branches.values()))])


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    for name in ('data', 'root', 'output'):
        parser.add_argument(name, type=Path)
    parser.add_argument('--steps', type=int, default=32)
    args = parser.parse_args()
    result = json.dumps(export(args.data, args.root, args.steps), allow_nan=False, separators=(',', ':'))
    args.output.write_text(result.replace('],[', '],\n[').replace('}},', '}},\n') + '\n')
