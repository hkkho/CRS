"""Run the shielded CFC-CELL 32-point history up to the selected device exposure."""
from pathlib import Path
import subprocess
import hashlib
import json
import sys

sys.path.insert(0, str(Path(__file__).resolve().parents[1]))
from BundleLibrary.generate import E6_HASH, read_procedures, deck

# Final steps on the upstream 32-point schedule. Keep the original earlier knots.
FINAL_STEP = {3600: 23, 5400: 25, 7200: 26, 12000: 28}


def verify_iaea_history(work):
    sys.path.insert(0, str(Path(__file__).resolve().parents[1] / 'BundleLibrary'))
    from BundleLibrary.export import parse
    baseline = Path(__file__).resolve().parents[2] / 'data/comparisons/independent-lattice.json'
    reference = json.loads(baseline.read_bytes())['branches']['reference']['rows']
    rows = list(parse((work / 'RESULT').read_text(encoding='ascii'), energy_bounds=(1e7, 0.625, 9.99999975e-6)))
    if len(rows) != 23 or abs(rows[-1][0] - 3600) > 0.01 or rows[-1][15] <= 0:
        raise ValueError('Unexpected device exposure or missing xenon')
    if [[float(f'{x:.9g}') for x in r] for r in rows[:-1]] != reference[:22]:
        raise ValueError('Shielded device history differs from IAEA69 lattice history')
    print('History matches all 22 shared points. Final MWd/t and Xe-135 per cubic metre', rows[-1][0], rows[-1][15])


def checkpoint_flux(text, burnup=3600):
    loop = 'WHILE LEVEL Nburn 1 + < DO'
    first = '    CFLUX := FLU: SYST LIBR'
    # The ELSE of IF LEVEL 1 > THEN is the fresh-only branch.
    fresh = ('  ELSE\n    LIBR := SHI: LIBR TRKS TLINES ;\n'
             '    SYST := ASM: LIBR TRKF TLINEF ;\n' + first)
    if (text.count(loop) != 1 or text.count(first) != 1 or text.count(fresh) != 1
            or 'FRESH' in text or text.count('  IF LEVEL 1 > THEN') != 1):
        raise ValueError('Unexpected CFC-CELL fresh checkpoint location')
    before = text.split(fresh)[0]
    if loop not in before or '  IF LEVEL 1 > THEN' not in before.split(loop)[1]:
        raise ValueError('Fresh checkpoint outside history loop')
    branch = before.split('  IF LEVEL 1 > THEN')[1]
    if (branch.count(':= EVO:') != 2 or branch.count('ENDIF ;') != 1
            or 'CFLUX := FLU: CFLUX SYST LIBR' not in branch):
        raise ValueError('Unexpected CFC-CELL depletion conditional')
    final_step = FINAL_STEP[burnup]
    return text.replace(loop, f"""SEQ_BINARY FRESH :: FILE './FRESH' ;
WHILE LEVEL {final_step + 1} < DO
  IF LEVEL {final_step} = THEN
    EVALUATE FSTP := {burnup:.1f} POW / ;
  ENDIF ;""").replace(first, '    FRESH := LIBR ;\n' + first)


def checkpoint_driver(driver):
    original = 'BFILE := BURNUP ;'
    if driver.count(original) != 1 or 'BFILE := LIBR ;' in driver:
        raise ValueError('Expected exactly one original BFILE checkpoint')
    return driver.replace(original, 'BFILE := LIBR ;')


def checkpoint(base, iaea=False, burnup=3600):
    library, digest = 'E6MLIB', E6_HASH
    if iaea:
        from IndependentLattice.generate_iaea import IAEA_HASH, adapt
        library, digest = 'IAEA69', IAEA_HASH
    work = base / ('dev-iaea/history' if iaea else 'dev/history')
    work.mkdir(parents=True)
    if hashlib.sha256((base / library).read_bytes()).hexdigest() != digest:
        raise ValueError(f'Expected {library}')
    (work / library).symlink_to(base / library)
    for name, text in read_procedures(base / 'Dragon/data/CFC-CELL_proc').items():
        if iaea and name == 'LIBRY.c2m':
            text = adapt(text)
        if name == 'FLUX.c2m':
            text = checkpoint_flux(text, burnup)
        (work / name).write_text(text, encoding='latin1')
    driver = checkpoint_driver(deck(1, 32))
    (work / 'history.x2m').write_text(driver)
    with (work / 'log').open('wb') as log:
        subprocess.run([base / 'Dragon/src/Dragon'], input=driver.encode(), cwd=work,
                       stdout=log, stderr=subprocess.STDOUT, check=True)
    if 'normal end of execution for dragon' not in (work / 'log').read_text(errors='replace'):
        raise RuntimeError('Incomplete CFC-CELL history')
    if iaea:
        verify_iaea_history(work)


if __name__ == '__main__':
    import argparse
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('base', type=Path)
    parser.add_argument('--iaea', action='store_true')
    parser.add_argument('--burnup', type=int, choices=FINAL_STEP, default=3600, help='History endpoint in MWd/tHM')
    args = parser.parse_args()
    if args.iaea and args.burnup != 3600:
        parser.error('The IAEA69 reference history verifies the 3600 MWd/tHM endpoint')
    checkpoint(args.base.resolve(), args.iaea, args.burnup)
