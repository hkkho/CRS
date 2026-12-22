"""Extract the non-fissile REFLECTR edit of the reference CFC-CELL RESULT."""
import argparse
import hashlib
from pathlib import Path
from export import vector


def read_moderator(text, iaea69=False):
    lines = [line.strip() for line in text.splitlines()]
    if lines.count('REFLECTR') != 1:
        raise ValueError('Expected exactly one REFLECTR edit')
    start = lines.index('REFLECTR')
    edit = lines[start:lines.index('L_MACROLIB', start) + 4]
    lower = 9.99999975e-6 if iaea69 else 1.99999995e-4
    if edit[2] != 'MACROLIB' or vector(edit, 'ENERGY', 3) != [1e7, 0.625, lower]:
        raise ValueError('Unexpected energy grid or edit')
    groups = []
    for group in (1, 2):
        first = next(i for i, line in enumerate(edit) if line.endswith(f'<-   {group:08}'))
        block = edit[first:edit.index('IPOS01', first)]
        if ([vector(block, key)[0] for key in ('NJJS00', 'IJJS00', 'IPOS00')] != [2, 2, 1]
                or vector(block, 'NFTOT')[0] != 0):
            raise ValueError('Expected non-fissile moderator with both scattering groups')
        groups.append(block)
    up, within_fast = vector(groups[0], 'SCAT00', 2)
    within_thermal, down = vector(groups[1], 'SCAT00', 2)
    values = {}
    for i, (block, scatter) in enumerate(zip(groups, (within_fast + down, within_thermal + up)), 1):
        a = vector(block, 'ABS')[0]
        d = vector(block, 'DIFF')[0]
        if (abs(vector(block, 'NTOT0')[0] - scatter - a) > 2e-6 or
                abs(vector(block, 'SIGS00')[0] - scatter) > 2e-6 or min(a, d, up, down) <= 0):
            raise ValueError('Inconsistent moderator balance')
        values[f'D{i}'] = d / 100
        values[f'A{i}'] = a * 100
    return dict(values, S12=down * 100, S21=up * 100)


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('result', type=Path)
    parser.add_argument('--iaea69', action='store_true')
    args = parser.parse_args()
    data = args.result.read_bytes()
    print('SHA256', hashlib.sha256(data).hexdigest())
    for field, value in read_moderator(data.decode('ascii'), args.iaea69).items():
        print(field, format(value, '.10g'))
