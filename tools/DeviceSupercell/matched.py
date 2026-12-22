"""Solve matched 3-D device states with one shared shielded CFC-CELL microlib."""
import argparse
from concurrent.futures import ThreadPoolExecutor
from pathlib import Path
import subprocess

from generate import STATES, adjuster, deck

STEEL = """MIX 11 346.15 7.9
  FE54 3.954 FE56 64.305 FE57 1.526 FE58 0.215
  CR50 0.793 CR52 15.894 CR53 1.837 CR54 0.476
  NI58 7.392 NI60 2.948 NI61 0.130 NI62 0.423 NI64 0.107"""
ZONE = """MIX 11 346.15 0.976
  H1H2O 11.19 O16 88.81
 MIX 12 346.15 1.0E-8
  D 100.0"""


IAEA_STEEL = """MIX 11 346.15 7.9
  FE = '2056' 70.0 CR = '52' 19.0 NI = '58' 11.0"""
IAEA_ZONE = """MIX 11 346.15 0.976
  H1 = '3001' 11.19 O16 = '6016' 88.81
 MIX 12 346.15 0.0014
  HE4 = '4' 100.0"""


def geometry(text, state):
    text = text.replace(':=  10 11 12 13 ;', ':=   6  7  8  9 ;').replace(':=  14          ;', ':=  10          ;')
    if state.startswith('adjuster'):
        return adjuster(text, state).replace('MIX 15 5 15 5 4 5', 'MIX 11 5 11 5 4 5')
    filling = 11 if state == 'zoneFull' else 12
    for label, value in [('mfill', filling), ('mgt', 4)] + [
            (prefix + str(j), material) for prefix in ('ms1', 'ms2', 'ms3', 'mf1', 'mf2')
            for j, material in enumerate([12, 4, 11, 4], 1)]:
        text = text.replace('<<' + label + '>>', str(5 if state == 'bare' else value))
    return text


def run(args, state):
    base = args.base.resolve()
    root = base / ('dev-iaea' if args.iaea else 'dev')
    library, kind, water, metal = ('IAEA69', 'WIMSD4', IAEA_ZONE, IAEA_STEEL) if args.iaea else (
        'E6MLIB', 'WIMSAECL', ZONE, STEEL)
    work = root / args.folder / state
    work.mkdir(parents=True)
    data = base / 'Dragon/data'
    for name in ('DimCell', 'DimFuel', 'DimLZC', 'GeoLZCM'):
        path = data / 'proc_LZC' / (name + '.c2m')
        text = path.read_text(encoding='latin1')
        if name == 'GeoLZCM':
            text = geometry(text, state)
        if name == 'DimCell':
            text = text.replace('5.168878', '5.16890').replace('6.587482', '6.58750')
        (work / path.name).write_text(text, encoding='latin1')
    (work / library).symlink_to(base / library)
    (work / 'INVENTORY').symlink_to(root / 'history' / args.checkpoint)
    text = deck((data / 'RegtestLZC_mccg.x2m').read_text(encoding='latin1'), state, args.density)
    insert = """SEQ_BINARY INVENTORY :: FILE './INVENTORY' ;
MicLib := INVENTORY ;
"""
    if state.startswith('zone') or state in ('adjusterInner', 'adjusterOuter'):
        is_zone = state.startswith('zone')
        insert += f"""MicLib := LIB: MicLib ::
 EDIT 0 NMIX {12 if is_zone else 11} CTRA WIMS
 MIXS LIB: {kind} FIL: '{library}'
 {water if is_zone else metal} ;
"""
    text = text.replace('PROCEDURE    MicWUC MicWULZC  ;', '')
    text = text[:text.index('EVALUATE LibSelect')] + insert + text[text.index('*  Transport calculations'):]
    text = text.replace('MODULE       NXT:', 'MODULE LIB: NXT:')
    (work / 'case.x2m').write_text(text)
    with (work / 'log').open('wb') as log:
        subprocess.run([base / 'Dragon/src/Dragon'], cwd=work, input=text.encode(),
                       stdout=log, stderr=subprocess.STDOUT, check=True)
    if 'normal end of execution for dragon' not in (work / 'log').read_text(errors='replace'):
        raise RuntimeError(state)
    print(state, 'finished', flush=True)


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('base', type=Path)
    parser.add_argument('folder')
    parser.add_argument('checkpoint', choices=['BFILE', 'FRESH'])
    parser.add_argument('--workers', type=int, default=4)
    parser.add_argument('--density', type=float, default=10)
    parser.add_argument('--states', nargs='+', default=STATES, choices=STATES)
    parser.add_argument('--iaea', action='store_true')
    args = parser.parse_args()
    with ThreadPoolExecutor(max_workers=args.workers) as pool:
        list(pool.map(lambda state: run(args, state), args.states))
