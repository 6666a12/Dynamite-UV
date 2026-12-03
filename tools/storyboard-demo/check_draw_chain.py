"""Windows Mobile renderer: compare real gameplay direct/instanced PNGs against independent pixel probes."""
import argparse
import json
import os
from pathlib import Path
import re
import subprocess

from PIL import Image, ImageChops
from check_dim_pixels import fixture
from verify_windows import GODOT, ROOT


def node(header, *body):
    return header + ' {\n' + '\n'.join(body) + '\n}\n'


def position(x, y):
    return f'base "position.x" {x}\nbase "position.y" {y}'


def prepare(pack, *, missing_late_image=False):
    fixture(pack)  # only a fresh, synthetic chart and silent WAV; never touch user charts
    sb = pack / 'storyboard'
    atlas = Image.new('RGBA', (32, 16), (255, 0, 0, 255))
    atlas.paste((0, 255, 0, 255), (16, 0, 32, 16))
    atlas.save(sb/'markers.png')
    script = ['storyboard 0', 'backdrop mode="replace" color="#000000"', 'asset "sheet" file="markers.png"',
              'region "r" asset="sheet" x=0 y=0 width=16 height=16', 'region "g" asset="sheet" x=16 y=0 width=16 height=16']
    atlas.save(sb/'early.png')
    script += ['asset "early" file="early.png"', node('sprite "prime-only" asset="early" clock="media-ms"',
               'active from=0 until=100', 'base "opacity" 0')]
    active = 'active from=0 until=1000'
    # A whole nearest-filtered run long enough to actually use MultiMesh. The first
    # glyph is unobscured and partially transparent; the remainder occupy a separate area.
    for i in range(36):
        script.append(node(f'sprite "quad-{i:02}" asset="sheet" clock="media-ms" order=-5', active,
                           'base "sampling" "nearest"', position(470 if not i else 580, 310),
                           'base "scale.x" 4\nbase "scale.y" 4', 'base "flip-x" #true', 'base "opacity" 0.5'))
    script.append(node('sprite "seq" clock="media-ms"', active, position(760, 310),
                       'base "scale.x" 4\nbase "scale.y" 4',
                       node('sequence mode="loop"', 'frame "r" duration-ms=500', 'frame "g" duration-ms=500')))
    # Off-axis gradient + rotated ancestor clip. Outside the rotated
    # window must remain black, not the full sprite / axis-aligned bounds.
    script.append(node('group "window" clock="media-ms"', active, position(980, 310), 'base "rotation" 45',
                       'clip-rect x=-34 y=-34 width=68 height=68',
                       node('shape "gradient" kind="rect" width=160 height=160', active,
                            node('linear-gradient from-x=0 from-y=0 to-x=1 to-y=1',
                                 'stop at=0 color="#ff0000"', 'stop at=1 color="#0000ff"'))))
    script.append(node('group "crop" clock="media-ms"', active, position(1200, 310), 'clip-rect x=-32 y=-8 width=64 height=16',
                       node('sprite "filtered" asset="g"', active, 'base "scale.x" 4\nbase "scale.y" 4')))
    for i, tint in enumerate(('#500000', '#005000')):
        script.append(node(f'shape "ellipse-{i}" kind="ellipse" width=100 height=65 clock="media-ms" order={i}',
                           active, position(1430, 310), f'base "tint" "{tint}"', 'base "blend" "add"'))
    # Five masks + real PNG crop particles. Exercise the direct fallback, long normal
    # procedural burst, normal/additive glow. Zero velocity keeps probes deterministic.
    for i, look in enumerate(('soft-dot','dot','ring','spark','shard','image')):
        source = f'look="{look}"' if look != 'image' else 'asset="g"'
        blend = 'add' if i == 5 else 'normal'
        script.append(node(f'emitter "dust-{i}" {source} clock="media-ms" order=2 blend="{blend}"',
                           'active from=0 until=10', f'origin x={430+i*190} y=580', 'size min=90 max=90',
                           'lifetime min-ms=1000 max-ms=1000', f'burst at=0 count={36 if i == 1 else 1}',
                           'life at=0 size=1 opacity=1 color="#ffffff"',
                           *(['glow width=12 strength=1 color="#0000ff"'] if i in (2,5) else [])))
    script.append(node('hud "judgment-line-left" clock="media-ms"', active, 'base "opacity" 0'))
    if missing_late_image:
        atlas.save(sb/'late.png')
        script += ['asset "late" file="late.png"', node('sprite "late-draw" asset="late" clock="media-ms"',
                   'active from=5000 until=6000', position(900, 555)),
                   node('hud "judgment-line-left" clock="media-ms"', 'active from=5000 until=6000', 'base "opacity" 0')]
    (sb/'dim.uvsb').write_text('\n'.join(script)+'\n', encoding='utf-8')


def run(engine, pack, out, direct=False, mode='', settings=None, renderer='mobile'):
    profile = out / 'profile'
    profile.mkdir(parents=True)
    env = {k:v for k,v in os.environ.items() if not k.startswith(('DUV_', 'DYNAMITE_UNIVERSE_'))}
    env.update(APPDATA=str(profile), LOCALAPPDATA=str(profile), DU_DRAW_OUT=str(out), DUV_VERIFY_PACK=str(pack),
               DUV_VERIFY_CHART_ID='dim', DUV_VERIFY_AUTO='1', DUV_VERIFY_FIXED_FPS='60', DUV_VERIFY_MODE='v2',
               DUV_BACKGROUND_DIM='0', DUV_STORYBOARD_NO_BATCH=str(int(direct)))
    if settings is not None:
        local = profile/'Godot'/'app_userdata'/'Dynamite Universe'
        local.mkdir(parents=True)
        (local/'settings.json').write_text(json.dumps(settings), encoding='utf-8')
        env.pop('DUV_BACKGROUND_DIM')
    env['DU_DRAW_CASE'] = mode
    if mode == 'clock':
        env.update(DUV_VERIFY_FIXED_FPS='4', DUV_VERIFY_START_GATE=str(out/'gate'),
                   DUV_VERIFY_READY=str(out/'ready'), DUV_VERIFY_TRACE=str(out/'trace.jsonl'))
    log = out / 'console.log'
    with log.open('xb') as stream:
        proc = subprocess.run([engine, '--path', ROOT/'client', '--windowed', '--resolution','960x540', '--audio-driver','Dummy',
                               '--max-fps','120','--rendering-method', renderer,'--script', Path(__file__).with_name('draw_chain_pixels.gd').resolve()],
                              env=env, stdout=stream, stderr=subprocess.STDOUT, timeout=50)
    text = log.read_text(encoding='utf-8',errors='replace')
    if mode:
        if proc.returncode or 'ERROR:' in text or f'DRAW_CHAIN_{mode.upper()} PASS' not in text or ('STORYBOARD_LOAD' in text) != (mode != 'stock'):
            raise RuntimeError(f'{mode}: unexpected gameplay mount/verification result, see {log}')
        return
    rows = re.findall(r'DRAW_CHAIN pose=([\w-]+) items=(\d+) batches=(\d+) visible=(true|false)', text)
    if proc.returncode or 'ERROR:' in text or len(rows)!=6 or rows[4][3]!='false' or any(
            vis != 'true' or int(items)<70 or (int(batches) != 0 if direct else int(batches)<2)
            for pose,items,batches,vis in rows if pose!='end'):
        raise RuntimeError(f'Expected actual direct and instanced draws + hidden exclusive end; see {log}: {rows}')


def inspect(path):
    with Image.open(path) as image:
        rgb=image.convert('RGB')
    def pixel(x,y): return rgb.getpixel((x*rgb.width//1920,y*rgb.height//1080))
    # Independent oracle: parity alone would miss two equally broken paths.
    def expect(x,y,color,tol=3):
        actual=pixel(x,y)
        if max(abs(a-b) for a,b in zip(actual,color))>tol:
            raise AssertionError(f'{path.name} at {x},{y}: {actual} != {color} +/-{tol}')
    expect(430,310,(0,128,0)); expect(510,310,(128,0,0))
    expect(760,310,(0,255,0) if path.stem=='second' else (255,0,0))
    expect(980,310,(188,0,188),5); expect(1015,345,(0,0,0)); expect(1200,310,(0,255,0)); expect(1200,336,(0,0,0))
    expect(1430,310,(80,80,0)); expect(1473,337,(0,0,0))
    for i in (0,1,3,4): expect(430+i*190,580,(255,255,255),4)
    expect(810,580,(0,0,0)); expect(840,580,(255,255,255),4); expect(1380,580,(0,255,0))
    for x in (853,1429):
        if pixel(x,580)[2] < 8: raise AssertionError(f'missing blue halo at {x}: {pixel(x,580)}')
    expect(184,540,(0,0,0))
    return rgb


def main():
    p=argparse.ArgumentParser(description=__doc__); p.add_argument('--godot',type=Path,default=GODOT);p.add_argument('--output',type=Path,required=True)
    args=p.parse_args(); out=args.output.resolve(); out.mkdir(parents=True,exist_ok=False)
    pack=out/'pack';prepare(pack)
    for direct in (True,False): run(args.godot.resolve(strict=True), pack, out/('direct' if direct else 'batch'), direct)
    for pose in ('first','second','back','paused-pressure'):
        a,b=(inspect(out/mode/(pose+'.png')) for mode in ('direct','batch'))
        # Keep unrelated, independently running UI animations outside the comparison.
        area=(a.width//6,a.height//4,a.width*4//5,a.height*2//3)
        difference=ImageChops.difference(a.crop(area),b.crop(area)); max_error=max(hi for _,hi in difference.getextrema())
        if max_error>2: raise AssertionError(f'{pose}: real direct vs batch difference {max_error} > 2')
    for mode in ('direct','batch'):
        with Image.open(out/mode/'first.png') as first, Image.open(out/mode/'end.png') as end:
            if min(end.convert('RGB').getpixel((end.width*184//1920, end.height//2))) < 15:
                raise AssertionError('exclusive end did not restore the stock judgment line')
            for pose in ('back', 'paused-pressure'):
                with Image.open(out/mode/(pose+'.png')) as again:
                    if ImageChops.difference(first.convert('RGB').crop(area), again.convert('RGB').crop(area)).getbbox():
                        raise AssertionError(f'{mode}: {pose} did not preserve the entire frozen/seeked draw region')
    for name, settings, renderer in [('off', {'storyboardEnabled': False}, 'mobile'),
                                     ('reduced', {'motionMode': 'reduced'}, 'mobile'),
                                     ('motion-off', {'motionMode': 'off'}, 'mobile'),
                                     ('compat', {}, 'gl_compatibility')]:
        run(args.godot, pack, out/name, mode='stock', settings={**settings, 'backgroundDimPercent': 37}, renderer=renderer)
    missing = out/'missing'
    prepare(missing/'pack', missing_late_image=True)
    run(args.godot, missing/'pack', missing, mode='missing')
    clock = out/'clock'
    run(args.godot, pack, clock, mode='clock', settings={'timingOffsetMs': 300, 'backgroundDimPercent': 0, 'storyboardHudEnabled': False})
    observed = [json.loads(line)['time'] for line in (clock/'trace.jsonl').read_text(encoding='utf-8').splitlines()]
    if observed[:2] != [.55, .8]: raise AssertionError(f'Expected calibrated judgement clocks .55, .8; got {observed}')
    for i,color in enumerate(((255,0,0),(0,255,0))):
        with Image.open(clock/f'clock-{i}.png') as frame:
            rgb=frame.convert('RGB')
            if rgb.getpixel((760*rgb.width//1920,310*rgb.height//1080)) != color or min(rgb.getpixel((184*rgb.width//1920,rgb.height//2))) < 15:
                raise AssertionError(f'frame {i}: sequence followed judge instead of media, or the HUD opt-out failed')
    print('DRAW CHAIN GPU PASS: sprites/sequence, rotated clip/gradient, additive ellipse, all masks, glow, direct/batch')
    print('GAMEPLAY GATES PASS: end/back, freeze + memory pressure, HUD opt-out, calibrated judge vs media, reduced/off, unsupported renderer')

if __name__=='__main__': main()
