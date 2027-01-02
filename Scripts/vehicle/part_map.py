"""Sorts every shell of the bicycle, minibike, motorcycle and gyrocopter into named parts, and draws a part map.

usage: part_map.py [bicycle minibike motorcycle gyrocopter]   (dump the prefabs first)
The tables are the record of which shell is which, read from pictures. A new vehicle: add its table and its PREFABS line.
"""
import colorsys, os, sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import numpy as np
from PIL import Image, ImageDraw, ImageFont

import meshlib as ml

def R(*spec):
    out = []
    for s in spec:
        out += list(range(s[0], s[1] + 1)) if isinstance(s, tuple) else [s]
    return out


# (part, shell list or rule(centre, size)); first match wins; the rest is the last entry's name
BIKE = {
    'mainFrame_LOD0': [
        ('chain', R(15)),
        ('rear derailleur', lambda c, s: c[0] > 0.085 and c[1] < 0.37 and c[2] < -0.55 and s.max() < 0.14),
        ('kickstand', R(34, 67, 80, 115, 116)),
        ('rear brake (calipers, straddle wire)', R(45, 47, 48, 49, 50, 59, 60, 65, 66, 73, 75, 77, 78, 83, 87, 111)),
        ('cables', R(14)),
        ('rear rack', R(10, 90, 102, 104, 105, 106, 108, 109, 112)),
        ('saddle and seat post', R(11, 42, 58, 61, 62, 63, 74, 117)),
        ('luggage, bottles, straps', lambda c, s: True if (c[2] < -0.42 and c[1] > 0.68) else False),
        ('luggage, bottles, straps', R(5, 6, 7, 9, 13, 17, 18, 21, 22, 23, 24, 25, 26, 28, 29, 33, 37, 41, 72, 76, 79, 85, 86)),
        ('chainstay guard and tape', R(8, 51, 52, 53, 54, 55, 56, 57)),
        ('frame and clamps', None)],
    'fork_LOD0': [
        ('front brake (calipers, straddle wire)', R(27, 28, 31, 32, 40, 41, 42, 44, 45, 47, 48, 55, 57)),
        ('brake levers and shifters', R(11, 12, 23, 24, 33, 34, 35, 36, 37, 38, 46, 53, 56, 58, 59, 60, 61, 63, 64)),
        ('cables', R(9)),
        ('mirror', R(29, 43)),
        ('handlebar, stem, bar ends', R(4, 17, 30, 39, 50, 54, 62, 65)),
        ('suspension fork, upper (tubes, crown)', R(0)),
        ('suspension fork, lower (dropouts, collars)', R(14, 16, 49, 51)),
        ('luggage, bottles, straps', None)],
    'crank_LOD0': [('chainring, crank arms, bottom bracket', None)],
    'pedal_LOD0': [('pedals', None)],
    'frontWheel_LOD0': [('front wheel', None)],
    'rearWheel_LOD0': [('rear wheel and sprocket', None)],
}
MINI = {
    'minibike_LOD0': [
        ('chain', R(0)),
        ('rear shocks', R(3, 4, 50, 53, 69, 70)),
        ('footpegs', lambda c, s: abs(c[0]) > 0.17 and c[1] < 0.27),
        ('exhaust', R(5, 7, 24, 76)),
        ('seat pad, rack and straps', lambda c, s: c[1] > 0.62 and c[2] < 0.08),
        ('tail lamp, rear fender and stays', R(29, 30, 61, 71, 72, 73, 74, 100)),
        ('bottles and straps', lambda c, s: c[1] > 0.45 and c[2] > 0.02 and abs(c[0]) > 0.05 and s.max() < 0.4),
        ('engine (block, barrel, fins, carburettor, pipes)', lambda c, s: 0.18 < c[1] < 0.6 and -0.2 < c[2] < 0.33 and abs(c[0]) < 0.17 and s.max() < 0.34),
        ('frame', None)],
    'fork_LOD0': [
        ('headlamp shell', lambda c, s: c[2] > 0.42 and 0.6 < c[1] < 0.85),
        ('suspension fork, lower', lambda c, s: c[1] < 0.5),
        ('brake lever and cable', lambda c, s: c[1] > 1.05 and s.max() < 0.16 and c[0] < -0.2 and s[0] < 0.14),
        ('handlebars, grips, yokes, fork upper', None)],
    'frontWheel_LOD0': [('front wheel', None)],
    'rearWheel_LOD0': [('rear wheel and sprocket', None)],
}


def moto_main():
    rods = R(276, 278, 279, 280, 281, 283, 284, 285, 286, 287, 288, 290, 291, 292, 294, 297)
    return [
        ('chain', R(0)),
        ('toothed drive belt and its pulleys', R(21, 55, 88, 227)),
        ('engine pushrods (16)', rods),
        ('rear shocks', R(30, 56, 60, 293, 299)),
        ('kickstand', R(180)),
        ('saddle', R(5, 7, 420, 426)),
        ('hide tank covers', R(6, 61, 80)),
        ('rear fender, rack, tail lamps', lambda c, s: c[2] < -0.93 and c[1] > 0.4),
        ('chain', []),
        ('footpegs and foot levers', R(112, 127, 129, 296)),
        ('frame and crash bars', R(1, 10, 12, 33, 63, 131, 165, 303, 388, 389, 419, 432)),
        ('radial engine, 8 cylinders', lambda c, s: 0.22 < c[1] < 1.08 and -0.22 < c[2] < 0.62 and s.max() < 0.62),
        ('frame and crash bars', None)]


MOTO = {
    'bike_LOD0': moto_main(),
    'frontFork_LOD0': [
        ('front fender', lambda c, s: s[2] > 0.45 and c[1] < 0.9),
        ('bird skull and feathers', lambda c, s: 0.85 < c[1] < 1.4 and abs(c[0]) < 0.2 and c[2] > 0.5 and s.max() > 0.17 and s[0] < 0.17),
        ('mirror', lambda c, s: abs(c[0]) > 0.3 and c[1] > 1.25),
        ('handlebars, grips, levers, switches', lambda c, s: abs(c[0]) > 0.14),
        ('front brake and axle blocks', lambda c, s: c[1] < 0.45),
        ('headlamp', lambda c, s: c[2] > 0.6 and 0.85 < c[1] < 1.15 and s.max() < 0.3),
        ('springer fork: sliding legs', lambda c, s: c[1] < 0.75),
        ('springer fork: yokes, tubes, springs, gauges', None)],
    'frontWheel_LOD0': [('front wheel', None)],
    'rearWheel_LOD0': [('rear wheel, sprocket, brake disc', None)],
}
STICK = R(42, 43, 163, 257, 262, 363, 367, 406, 416, 636)
PEDALS = R(110, 111, 113, 114, 122, 123, 124, 126, 218, 220, 223, 253, 295, 309, (669, 673), 675, 676, 677)
GYRO = {
    'gyrocopter_LOD0': [
        ('nose wheel', R(6, 47)),
        ('nose wheel leg and steering strut', R(80, 188)),
        ('control stick', STICK),
        ('rudder pedals and their cylinders', PEDALS),
        ('instrument panel and gauges', R(54, 55, 56, 57, 58, 59, 117, 128)),
        ('seats', R(14, 15, 29, 30, 33, 34)),
        ('nose cowl', lambda c, s: c[2] > 1.55 and 0.42 < c[1] < 1.2 and s.max() > 0.5 and s[0] > 0.5),
        ('packs, bottles, straps', lambda c, s: (abs(c[0]) > 0.27 and 0.3 < c[1] < 1.55 and 0.05 < c[2] < 0.8 and s.max() < 0.62 and not (c[1] < 0.8 and s.max() > 0.5))),
        ('packs, bottles, straps', R(0, 1, 2, 3, 27, 28)),
        ('exhaust pipes', R(25, 26)),
        ('flat engine (cylinders, intake, pipes, radiator can)', lambda c, s: 0.65 < c[1] < 1.95 and -0.85 < c[2] < -0.05 and s.max() < 0.8),
        ('mast, control rods, rotor head mount', lambda c, s: c[1] > 1.75),
        ('keel, axle, struts and frame', None)],
    'rotorHead_LOD0': [('rotor (2 blades) and teeter head', None)],
    'propeller_LOD0': [('pusher propeller (3 blades), spinner, pulley', None)],
    'wheel_LOD0': [('main wheels', None)],
    'tailPlanes_LOD0': [('tail fin and stabilisers', None)],
    'headLight_LOD0': [('headlamp', None)],
}
TABLES = dict(bicycle=BIKE, minibike=MINI, motorcycle=MOTO, gyrocopter=GYRO)
PREFABS = dict(bicycle='VBikeMountainP', minibike='VBikeMiniP', motorcycle='VMotorcycleP', gyrocopter='VGyrocopterP')


def draw_map(key, table):
    allm = ml.load(PREFABS[key])
    names, V, T, P, counts = [], [], [], [], {}
    base = 0
    for m in allm:
        if m['mesh'] not in table or (key != 'gyrocopter' and m['mesh'] == 'headLight_LOD0'):
            continue
        rules = table[m['mesh']]
        part_of = np.zeros(m['lab'].max() + 1, int)
        for i in range(m['lab'].max() + 1):
            p = m['v'][np.unique(m['t'][m['lab'] == i])]
            c = (p.min(0) + p.max(0)) / 2
            s = p.max(0) - p.min(0)
            for name, rule in rules:
                if rule is None or (i in rule if isinstance(rule, list) else rule(c, s)):
                    break
            if name not in names:
                names.append(name)
            part_of[i] = names.index(name)
            counts[name] = counts.get(name, 0) + 1
        V.append(m['v'])
        T.append(m['t'] + base)
        P.append(part_of[m['lab']])
        base += len(m['v'])
    V, T, P = np.vstack(V), np.vstack(T), np.concatenate(P)
    pal = [colorsys.hsv_to_rgb((i * 0.618034) % 1, [0.85, 0.5, 0.9][i % 3], [1.0, 0.95, 0.6][i % 3]) for i in range(len(names))]
    pal = (np.array(pal) * 255)
    for i, n in enumerate(names):
        if n.startswith('frame') or n.startswith('keel'):
            pal[i] = (170, 170, 170)
    col = pal[P]
    W, H = 1200, 950
    sheet = Image.new('RGB', (W * 2 + 520, H * 2), 'white')
    for k, (title, axes) in enumerate([('left side', 'left'), ('right side', 'right'), ('front 3/4', 'q'), ('top', 'top')]):
        im = ml.view(V, T, col, np.array(ml.VIEWS[axes], float), (W, H))
        ImageDraw.Draw(im).text((8, 4), key + ': ' + title, fill='black')
        sheet.paste(im, ((k % 2) * W, (k // 2) * H))
    d = ImageDraw.Draw(sheet)
    font = ImageFont.truetype('arial.ttf', 22)
    for i, n in enumerate(names):
        y = 20 + i * 40
        d.rectangle([W * 2 + 10, y, W * 2 + 40, y + 28], fill=tuple(int(x) for x in pal[i]))
        d.text((W * 2 + 50, y + 2), '%s (%d)' % (n, counts[n]), fill='black', font=font)
    sheet.save(ml.work(PREFABS[key], 'parts.png'))
    print(key, sum(counts.values()), 'shells:', {n: counts[n] for n in names})

if __name__ == '__main__':
    for key in sys.argv[1:] or TABLES:
        draw_map(key, TABLES[key])
