"""Run DRAGON CFC-CELL branches in isolated directories (Python 3.10+, Linux)."""
import argparse
import concurrent.futures
import hashlib
import math
from pathlib import Path
import shutil
import subprocess

E6_HASH = 'efe9d674bb051b07249fb60a07fb301ad0b64395da1c84db8d416246f7471a38'
PROCEDURES_HASH = 'd87a3aeeaf3bd8373a9b9890f6018b7640dbaef5fe27567eb15a7300e883f6ad'
HISTORIES = (1, 19, 20, 21)
CREEP = {28: 3.3, 29: 5.1}
# Matched perturbations for the offline coolant study. Keep them out of the
# default library export. Coordinates use K and g/cm³, as in CFC-CELL.
COOLANT_STUDY = {
    31: ('coldDense', 960.15, 539.15, 0.845),
    32: ('coldLight', 960.15, 539.15, 0.740),
    33: ('warmDense', 960.15, 583.15, 0.845),
    34: ('warmLight', 960.15, 583.15, 0.740),
    35: ('hotFuelNominalCoolant', 1320.0, 562.15, 0.8064),
    36: ('hotFuelWarmLight', 1320.0, 583.15, 0.740),
}
EXTRA = {
    22: ('TFuelP', 'TFuelD', 'DModeP', 'DModeD'),
    23: ('TFuelP', 'TFuelD', 'DModeP', 'DModeU'),
    24: ('TFuelP', 'TFuelU', 'DModeP', 'DModeD'),
    25: ('TFuelP', 'TFuelU', 'DModeP', 'DModeU'),
    26: ('PCoolP', '99.5'),
    27: ('GadP', '1.0E-6'),
    30: ('TFuelP', '1100.0', 'DModeP', '1.060'),
}
for case, (_, fuel, temperature, density) in COOLANT_STUDY.items():
    EXTRA[case] = ('TFuelP', f'{fuel:.2f}', 'TCoolP', f'{temperature:.2f}', 'DCoolP', f'{density:.5f}')


def deck(case, steps):
    geometry = int(case in CREEP)
    # Reuse the single-branch procedure for extra coordinates. The edited
    # PERTRB routine supplies the actual state to both LIBRY and FLUXP.
    if case in EXTRA or case in CREEP:
        case = 2
    header = f"""MODULE END: ;
PROCEDURE GEOMTY LIBRY FLUX FLUXP ;
SEQ_BINARY TLINES TLINEF ;
LINKED_LIST TRKS TRKF COMPO COMPOR LIBR EDITN BURNUP EDIREF BRNREF ;
SEQ_ASCII RESULT :: FILE './RESULT' ;
INTEGER CALCU Nburn := {case} {steps} ;
"""
    if case in HISTORIES:
        return header + """SEQ_BINARY EFILE :: FILE './EFILE' ;
SEQ_BINARY BFILE :: FILE './BFILE' ;
TRKS TRKF TLINES TLINEF := GEOMTY :: 0 ;
LIBR := LIBRY :: <<CALCU>> ;
EDITN COMPO COMPOR LIBR BURNUP := FLUX
 LIBR TRKS TRKF TLINES TLINEF :: <<CALCU>> <<Nburn>> 30000.0 ;
EFILE := EDITN ;
BFILE := BURNUP ;
RESULT := EDITN ;
END: ;
QUIT .
"""
    return header + f"""SEQ_BINARY EFILE :: FILE './EFILE' ;
SEQ_BINARY BFILE :: FILE './BFILE' ;
TRKS TRKF TLINES TLINEF := GEOMTY :: {geometry} ;
LIBR := LIBRY :: <<CALCU>> ;
EDIREF := EFILE ;
BRNREF := BFILE ;
EDITN COMPO COMPOR LIBR := FLUXP
 LIBR EDIREF BRNREF TRKS TRKF TLINES TLINEF :: <<CALCU>> <<Nburn>> ;
RESULT := EDITN ;
END: ;
QUIT .
"""


def procedures(original, case):
    for name, text in original.items():
        if case in CREEP and name == 'CREEP.c2m':
            # Fixed tube metal area, with the bundle displacement in GEOMTY.
            inner = 5.16890 * (1 + CREEP[case] / 100)
            outer = math.sqrt(inner**2 + 5.60320**2 - 5.16890**2)
            text = text.replace('* CREPT PT', f'ELSE\n EVALUATE PtRin PtRout := {inner:.8f} {outer:.8f} ;')
        if case in CREEP and name == 'PERTRB.c2m':
            text = text.replace('EVALUATE TFuelP := TFuelU ;', 'EVALUATE TFuelP := TFuel ;')
        if case in EXTRA and name == 'PERTRB.c2m':
            params = EXTRA[case]
            body = '\n'.join(f'EVALUATE {k} := {v} ;' for k, v in zip(params[::2], params[1::2]))
            old = 'EVALUATE TFuelP := TFuelU ;'
            if text.count(old) != 1:
                raise ValueError('Unexpected perturbation procedure')
            text = text.replace(old, body)
        if name == 'FLUXP.c2m':
            # Upstream upper poison values equal the sentinel reference.
            # Explicitly remove one isotope from each depleted composition.
            for isotope, index in [('Xe', 14), ('Sm', 15), ('Np', 16)]:
                old = f'IF {isotope} {isotope}Ref <> THEN'
                if text.count(old) != 1:
                    raise ValueError('Unexpected isotope procedure')
                text = text.replace(old, f'IF CALCU {index} = THEN')
        yield name, text


def read_procedures(directory):
    files = {p.name: p.read_text(encoding='latin1') for p in sorted(directory.glob('*.c2m'))}
    if hashlib.sha256(''.join(files.values()).encode('latin1')).hexdigest() != PROCEDURES_HASH:
        raise ValueError('Expected the pinned CFC-CELL procedures')
    return files


def run(args, case):
    work = args.output / str(case)
    work.mkdir(parents=True)
    shutil.copyfile(args.library, work / 'E6MLIB')
    for name, text in procedures(args.original, case):
        (work / name).write_text(text, encoding='latin1')
    if case not in HISTORIES:
        for name in ('EFILE', 'BFILE'):
            shutil.copyfile(args.output / '1' / name, work / name)
    driver = deck(case, args.steps)
    (work / 'cell.x2m').write_text(driver)
    with (work / 'log').open('wb') as log:
        subprocess.run([args.dragon], input=driver.encode(), cwd=work, stdout=log,
                       stderr=subprocess.STDOUT, check=True)
    log = (work / 'log').read_text(errors='replace')
    if 'normal end of execution for dragon' not in log or not (work / 'RESULT').stat().st_size:
        raise ValueError(f'Missing results for branch {case}')
    print('Completed', case, flush=True)


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    for name in ('dragon', 'data', 'library', 'output'):
        parser.add_argument(name, type=Path)
    parser.add_argument('--steps', type=int, default=14)
    parser.add_argument('--workers', type=int, default=10)
    parser.add_argument('--cases', type=int, nargs='+', choices=range(1, 37), default=list(range(1, 31)))
    args = parser.parse_args()
    if not 3 <= args.steps <= 99 or args.workers < 1:
        parser.error('Choose 3 to 99 depletion points and at least one worker')
    if any((args.output / str(case)).exists() for case in args.cases):
        parser.error('Choose a new directory or run only missing branches')
    args.original = read_procedures(args.data / 'CFC-CELL_proc')
    args.dragon = args.dragon.resolve()
    if hashlib.sha256(args.library.read_bytes()).hexdigest() != E6_HASH:
        parser.error('Expected the E6MLIB from the DRAGON non-regression archive')
    with concurrent.futures.ThreadPoolExecutor(args.workers) as pool:
        jobs = {i: pool.submit(run, args, i) for i in HISTORIES if i in args.cases}
        if 1 in jobs:
            jobs[1].result()
        jobs.update({i: pool.submit(run, args, i) for i in args.cases if i not in HISTORIES})
        for job in jobs.values():
            job.result()
