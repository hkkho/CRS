"""Export burnup-resolved poison and heating diagnostics from two matched DRAGON runs."""
import argparse
import hashlib
import json
import math
from pathlib import Path
import re

from export import BASE, HEADER, matched_results
from generate import E6_HASH, PROCEDURES_HASH

# CFC-CELL aliases for the five fission-yield parents in the E6MLIB chain.
FISSILE = {'PU241': 'FP1', 'PU239': 'FP9', 'U238': 'FU8', 'U235': 'FU5', 'U233': 'FU3'}
REVISION = 'd918abcd1d258e9841f1cb10d3d190d98325a762'
ISOTOPE = re.compile(r'^-> +3 +0 +0 +-1 +<- +[0-9]{8} *$', re.M)


def digest(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()


def record(block, name):
    return block.split('\n' + name + ' ', 1)[1].split('\n->', 1)[0].splitlines()[1:]


def values(block, name, convert=float):
    return [convert(value) for value in ' '.join(record(block, name)).split()]


def names(block, name, count):
    packed = ''.join(record(block, name)[math.ceil(3 * count / 8):])
    if len(packed) != 12 * count:
        raise ValueError(f'Inconsistent EDI name record {name}')
    return [packed[i:i + 8].strip() for i in range(0, len(packed), 12)]


def audit_row(block, row, removed):
    macro, remainder = block.split('\nDEPL-CHAIN ', 1)
    chain, micro = remainder.split('\nISOTOPESLIST ', 1)
    flux, heating = ([float(value) for value in re.findall(rf'^{field}[^\n]*\n +([0-9.E+-]+)', macro, re.M)]
                     for field in ('FLUX-INTG', 'H-FACTOR'))
    if len(flux) != 2 or len(heating) != 2 or min(flux + heating) <= 0:
        raise ValueError('Expected two positive flux integrals and heating coefficients')
    ratio = flux[1] / flux[0]
    b1_ratio = row[11] / (row[6] + row[12] + row[4] * row[2])
    if not math.isclose(ratio, b1_ratio, rel_tol=2e-5):
        raise ValueError(f'B1 thermal balance does not reproduce the EDI flux ratio at {row[0]}')

    densities = values(micro, 'ISOTOPESDENS')
    aliases = names(micro, 'ISOTOPESUSED', len(densities))
    inventory = dict(zip(aliases, densities))
    entries = ISOTOPE.split(micro.split('\nISOTOPESUSED ', 1)[0])[1:]
    isotopes = {record(entry, 'ALIAS')[-1][:8].strip(): entry for entry in entries}
    if len(isotopes) != len(aliases) or set(isotopes) != set(aliases):
        raise ValueError('Microscopic records differ from EDI inventory')
    xe_capture = values(isotopes['XE5'], 'NG')
    macro_fissions = sum(f * xs / 100 for f, xs in zip(flux, row[7:9]))
    rates = {alias: inventory[alias] * sum(f * xs for f, xs in zip(flux, values(isotopes[alias], 'NFTOT')))
             for alias in FISSILE.values()}
    if not math.isclose(sum(rates.values()), macro_fissions, rel_tol=0.01):
        raise ValueError('Fission-yield parents fail to account for 99% of macroscopic fission')

    state = values(chain, 'STATE-VECTOR', int)
    count, parent_count, product_count = state[:3]
    n_reactions = state[7]
    chain_names = names(chain, 'ISOTOPESDEPL', count)
    reactions = values(chain, 'DEPLETE-REAC', int)[1::n_reactions]
    yields = values(chain, 'FISSIONYIELD')
    parent_ids = {name: reactions[chain_names.index(name)] for name in FISSILE}
    if (len(reactions) != count or len(yields) != parent_count * product_count
            or sorted(parent_ids.values()) != [100 * i + 4 for i in range(1, parent_count + 1)]):
        raise ValueError('Unexpected depletion-chain yield indexing')

    def effective_yield(product):
        offset, kind = divmod(reactions[chain_names.index(product)], 100)
        if kind != 5 or not 1 <= offset <= product_count:
            raise ValueError(f'Expected fission-yield record for {product}')
        return sum(rates[alias] * yields[(offset - 1) * parent_count + parent_ids[name] // 100 - 1]
                   for name, alias in FISSILE.items()) / sum(rates.values())

    density_delta = row[15] - removed[15]
    return dict(burnupMWdPerT=row[0], b1ThermalToFast=ratio,
                zeroBucklingThermalToFast=row[11] / (row[6] + row[12]),
                xe135PerM3=row[15], xeCaptureM2=[x * 1e-28 for x in xe_capture],
                removalDifferenceM2=[(row[g] - removed[g]) / density_delta for g in (5, 6)] if density_delta > 1e12 else None,
                iodineChainYield=effective_yield('I135'), xenonDirectYield=effective_yield('XE135'),
                heatingMeVPerFission=sum(f * h for f, h in zip(flux, heating)) / macro_fissions / 1e6,
                pu239FissionFraction=rates['FP9'] / macro_fissions)


def export(data, root, steps):
    results = matched_results(data, root, (14,), steps)
    reference, reference_rows = results[1]
    removed, removed_rows = results[14]
    if any(row[15] > 1e12 for row in removed_rows):
        raise ValueError('Expected matched exposure knots with no Xe-135 in the perturbation')
    rows = [audit_row(block, row, partner) for block, row, partner in
            zip(HEADER.split(reference.read_text(encoding='ascii'))[2::2], reference_rows, removed_rows)]
    hashes = {'reference': digest(reference), 'withoutXe135': digest(removed)}
    return dict(revision=REVISION, e6mlibSha256=E6_HASH, proceduresSha256=PROCEDURES_HASH,
                powerMWPerT=BASE['powerMWPerT'], energyBoundsEv=[1e7, 0.625, 0.0002], resultSha256=hashes, rows=rows)


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    for name in ('data', 'root', 'output'):
        parser.add_argument(name, type=Path)
    parser.add_argument('--steps', type=int, default=32)
    args = parser.parse_args()
    args.output.write_text(json.dumps(export(args.data, args.root, args.steps), allow_nan=False, indent=2) + '\n')
