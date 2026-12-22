"""Write the signed whole-supercell differences used for the offline device model."""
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


if __name__ == '__main__':
    data = json.loads((ROOT / 'device-supercell.json').read_bytes())
    with (ROOT / 'device-increments.csv').open('w', encoding='utf-8', newline='') as output:
        write_increments(data['states'], output)
