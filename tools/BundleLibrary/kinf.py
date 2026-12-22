"""Audit the exported DRAGON two-group library without running the game."""
import argparse
import json
from pathlib import Path


def average(rows, end):
    """Constant-power mean k-infinity from fresh fuel to end (MWd/t)."""
    if rows[0][0] != 0 or not 0 < end <= rows[-1][0]:
        raise ValueError("Expected a fresh-fuel grid and an in-range discharge")
    area = 0.0
    for left, right in zip(rows, rows[1:]):
        width = right[0] - left[0]
        if width <= 0:
            raise ValueError("Burnup must increase")
        span = min(end, right[0]) - left[0]
        final = left[1] + (right[1] - left[1]) * span / width
        area += span * (left[1] + final) / 2
        if end <= right[0]:
            return area / end


def crossing(rows, target, low=5000, high=12000):
    """Find the descending crossing in a specified discharge bracket."""
    if not low < high or not average(rows, low) >= target >= average(rows, high):
        raise ValueError("Missing descending crossing")
    for _ in range(48):
        mid = (low + high) / 2
        if average(rows, mid) > target:
            low = mid
        else:
            high = mid
    return (low + high) / 2


def reconstruct(row):
    """Return production/absorption at the critical spectrum and k at B^2."""
    (_, _, b2, df, dt, af, at, _, _, nf, nt, down, up, cf, ct) = row[:15]
    fast, thermal = af + df * b2, at + dt * b2
    # Thermal equation at k=1 gives the thermal-to-fast flux ratio.
    ratio = (down + ct * nf) / (thermal + up - ct * nt)
    kinf = (nf + nt * ratio) / (af + at * ratio)
    # Independent two-group eigenvalue including leakage in both groups.
    k = (nf * (thermal * cf + up) + nt * (fast * ct + down)) / (
        fast * thermal + fast * up + thermal * down)
    return kinf, k


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('library', nargs='?', type=Path,
                        default=Path(__file__).resolve().parents[2] / 'data/comparisons/bundle37.json')
    parser.add_argument('--discharge', action='append', type=float, default=[],
                        help='Additional discharge burnup in MWd/kgHM')
    args = parser.parse_args()
    path = args.library
    branches = json.loads(path.read_bytes())['branches']
    errors = []
    for branch in branches.values():
        for row in branch['rows']:
            kinf, k = reconstruct(row)
            errors.append((abs(kinf - row[1]), abs(k - 1)))
    print(f'{len(errors)} rows, maximum absolute errors in k-infinity and k(B^2)',
          *map(max, zip(*errors)))
    reference = branches['reference']['rows']
    target = 2064000 / (19.1 * 15)
    for discharge in (7100, target, 7500, 8000, *(x * 1000 for x in args.discharge)):
        print(f'{discharge / 1000:.4f} MWd/kgHM, mean k-infinity {average(reference, discharge):.7f}')
    for name in ('lowPower', 'intermediatePower', 'highPower'):
        if name not in branches:
            continue
        branch = branches[name]
        power = branch['changes']['powerMWPerT']
        print(f"{power} MW/t, mean k-infinity at 7.1 and {target / 1000:.4f} MWd/kgHM "
              f"{average(branch['rows'], 7100):.7f} {average(branch['rows'], target):.7f}")
    for target in (1.045, 1.040):
        print(f'{target:.3f} at {crossing(reference, target) / 1000:.5f} MWd/kgHM')
