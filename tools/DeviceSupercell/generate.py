"""Generate independent DRAGON 5 Gentilly supercell cases using its LZC test procedures."""
import argparse
from concurrent.futures import ThreadPoolExecutor
import hashlib
from pathlib import Path
import subprocess

LIB_HASH = '9a14c852e4a565ab3f27d2bed8e2b2e38f0aef6fdd91cb1c31ca7021da5143b6'
SOURCE_HASH = 'af6d2caf5489641a5390b21d434d76d63c7d52b207e1c4f4756b0b6bae680ddc'
STATES = ('bare', 'zoneEmpty', 'zoneFull', 'adjusterBare', 'adjusterEmpty',
          'adjusterInner', 'adjusterOuter')
SUPPORT = [0.5715, 0.28575, 0.4953]


def deck(source, state, density):
    # Retain upstream 2-D self shielding and the 3-D MOC tracking setup.
    text = source[:source.index('EVALUATE Position := "NO"')]
    text = text.replace('PROCEDURE    assertS ;', "SEQ_ASCII RESULT :: FILE './RESULT' ;")
    if state.startswith('adjuster'):
        text += """MicLib := LIB: MicLib ::
 EDIT 0 NMIX 15 CTRA WIMS
 MIXS LIB: WIMSD4 FIL: 'IAEA69'
 MIX 15 345.66 7.9
 FE = '2056' 70.0 CR = '52' 19.0 NI = '58' 11.0 ;
"""
        text = text.replace("MODULE       NXT:", "MODULE LIB: NXT:")
    else:
        pos = {'bare': 'NO', 'zoneEmpty': 'OUT', 'zoneFull': 'IN'}[state]
        text += f"""EVALUATE Position := "{pos}" ;
EVALUATE Type := "32" ;
MicLib := MicWULZC MicLib :: <<PrtLev>> <<Position>> <<Type>> ;
"""
    text += source.split('MicLib := DELETE: MicLib ;', 1)[1].split('Temp := VolTrk ;')[0]
    text = text.replace('8 10.0 ;', f'8 {density:.3f} ;')
    text += """VolTrk := MCCGT: VolTrk IntLine Geometry ::
 EDIT 1 MAXI 200 EPSI 1E-9 DIFC TMT KRYL 0 SCR 0 HDD 0.0 ;
Pij := ASM: MicLib VolTrk IntLine :: ARM ;
Flux := FLU: Pij MicLib VolTrk IntLine ::
 EDIT 2 TYPE K THER 5 5E-5 ;
Edit := EDI: Flux MicLib VolTrk ::
 EDIT 1 COND 0.625 MERGE COMP MICR ALL SAVE ON 'DEVICE' ;
RESULT := Edit ;
END: ;
QUIT .
"""
    return text


def adjuster(geometry, state):
    # Table 10 in IAEA TECDOC 1994, centimetres. Only the 3-D device is changed.
    start = geometry.index('::: LZC := GEO: CARCELY 2 1 1 1')
    end = geometry.index('*----', start)
    shim, tube = ('0.710', '3.690') if state == 'adjusterOuter' else ('0.650', '3.725')
    steel = 15 if state in ('adjusterInner', 'adjusterOuter') else 5
    guide = 5 if state == 'adjusterBare' else 4
    return geometry[:start] + f"""::: LZC := GEO: CARCELY 5 1 1 1
      MESHX <<XLFmax>> <<XRFmin>>
      MESHY <<YFmin>> <<YFmax>>
      MESHZ <<ZFmin>> <<ZFmax>>
      RADIUS 0.0 {shim} 3.607 {tube} 4.519 4.572
      MIX {steel} 5 {steel} 5 {guide} 5
    ;
""" + geometry[end:]


def run(args, state):
    cwd = args.work / state
    cwd.mkdir(parents=True)
    for p in sorted((args.data / 'proc_LZC').glob('*.c2m')):
        text = p.read_text(encoding='latin1')
        if p.name == 'GeoLZCM.c2m' and state.startswith('adjuster'):
            text = adjuster(text, state)
        (cwd / p.name).write_text(text, encoding='latin1')
    (cwd / 'IAEA69').symlink_to(args.library.resolve())
    text = deck((args.data / 'RegtestLZC_mccg.x2m').read_text(encoding='latin1'), state, args.density)
    (cwd / 'case.x2m').write_text(text)
    with (cwd / 'log').open('wb') as log:
        subprocess.run([args.dragon.resolve()], cwd=cwd, stdout=log, stderr=subprocess.STDOUT,
                       input=text.encode(), check=True)
    if 'normal end of execution for dragon' not in (cwd / 'log').read_text(errors='replace'):
        raise RuntimeError(state)
    print(state, 'completed', flush=True)


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    for arg in ('dragon', 'data', 'library', 'work'):
        parser.add_argument(arg, type=Path)
    parser.add_argument('--workers', type=int, default=2)
    parser.add_argument('--density', type=float, default=10.0)
    parser.add_argument('--states', nargs='+', default=STATES, choices=STATES)
    args = parser.parse_args()
    if hashlib.sha256(args.library.read_bytes()).hexdigest() != LIB_HASH:
        raise ValueError('Expected the little-endian reference IAEA69')
    sources = [args.data / 'RegtestLZC_mccg.x2m', *sorted((args.data / 'proc_LZC').glob('*.c2m'))]
    if hashlib.sha256(b''.join(p.read_bytes().replace(b'\r\n', b'\n') for p in sources)).hexdigest() != SOURCE_HASH:
        raise ValueError('Incompatible LZC procedures')
    with ThreadPoolExecutor(max_workers=args.workers) as pool:
        list(pool.map(lambda s: run(args, s), args.states))
