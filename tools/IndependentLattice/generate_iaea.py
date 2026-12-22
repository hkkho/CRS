"""Matched DRAGON reference run with the 69-group WLUP library."""
import argparse
import hashlib
from decimal import Decimal
from pathlib import Path
import re
import subprocess
import sys

sys.path.insert(0, str(Path(__file__).resolve().parents[1] / 'BundleLibrary'))
from generate import deck, procedures, read_procedures

IAEA_HASH = '9a14c852e4a565ab3f27d2bed8e2b2e38f0aef6fdd91cb1c31ca7021da5143b6'


ALLOYS = dict(ZR=91, NB=93, FE=2056, CR=52, NI=58)
# Elemental sums of the pinned CFC-CELL input, in source order (wt%).
# Preserve the source totals, including its omitted alloy constituents.
ELEMENT_SUMS = [
    ('ZR', '97.313281'), ('NB', '2.58'), ('FE', '.0467802'), ('CR', '.0080879'), ('NI', '.0034999'),
    ('ZR', '98.2089873'), ('FE', '.1350005'), ('NI', '.0549999'), ('CR', '.0999987'),
    ('ZR', '98.1819872'), ('FE', '.2100008'), ('NI', '.007'), ('CR', '.0999987')]


def collapse_alloys(text):
    groups = []
    out = []
    previous = None
    for line in text.splitlines(keepends=True):
        match = re.match(r'\s*(ZR|NB|FE|CR|NI)\d', line)
        if not match:
            out.append(line)
            previous = None
            continue
        element = match[1]
        fields = line.split()
        if len(fields) != 2:
            raise ValueError(f'Unexpected alloy entry {line!r}')
        value = Decimal(fields[1].upper().replace('D', 'E'))
        if not value.is_finite() or value < 0:
            raise ValueError(f'Invalid alloy weight {line!r}')
        if previous == element:
            value += groups.pop()[1]
            out.pop()
        groups.append((element, value))
        out.append(f"          {element} = '{ALLOYS[element]}' {value:.8f}\n")
        previous = element
    if groups != [(element, Decimal(weight)) for element, weight in ELEMENT_SUMS]:
        raise ValueError('Unexpected CFC-CELL alloy masses or ordering')
    return ''.join(out)


def adapt(text):
    text = text.replace('E6MLIB', 'IAEA69').replace('WIMSAECL', 'WIMSD4')
    ids = dict(U233=9233, U234=234, U235=2235, U236=236, U238=8238, O16=6016,
               H1H2O=3001, DD2O=3002, B10=10, B11=11, GD155=2155, GD157=2157,
               PU239=6239, PU240=1240, PU241=1241, PU242=242, NP239=1939,
               XE135=4135, SM149=4149)
    for name, code in ids.items():
        text = re.sub(r'\b' + name + r"\b", f"'{code}'", text)
    for name, code in dict(AM241=951, AM242M=952, AM243=953).items():
        text = text.replace(name, f"{name} = '{code}'")
    text = collapse_alloys(text)
    text = re.sub(r"^ +('10') +([0-9.]+)", r"          B10 = \1 \2", text, flags=re.M)
    return text.replace("          C             27.11", "          C = '2012' 27.11").replace("          '6016'           72.89", "          O16 = '6016' 72.89")


def run(root, directory, steps):
    library = root / 'IAEA69'
    if hashlib.sha256(library.read_bytes()).hexdigest() != IAEA_HASH:
        raise ValueError('Unexpected IAEA69 library')
    original = read_procedures(root / 'Dragon/data/CFC-CELL_proc')
    directory.mkdir(parents=True)
    (directory / 'IAEA69').symlink_to(library.resolve())
    for name, text in procedures(original, 1):
        if name == 'LIBRY.c2m':
            text = adapt(text)
        (directory / name).write_text(text, encoding='latin1')
    driver = deck(1, steps)
    (directory / 'cell.x2m').write_text(driver)
    with (directory / 'log').open('wb') as log:
        subprocess.run([(root / 'Dragon/src/Dragon').resolve()], input=driver.encode(), cwd=directory,
                       stdout=log, stderr=subprocess.STDOUT, check=True)
    if 'normal end of execution for dragon' not in (directory / 'log').read_text(errors='replace'):
        raise ValueError('Incomplete run')


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('root', type=Path)
    parser.add_argument('directory', type=Path)
    parser.add_argument("--steps", default=14, type=int, choices=(14, 32))
    args = parser.parse_args()
    run(args.root, args.directory, args.steps)
