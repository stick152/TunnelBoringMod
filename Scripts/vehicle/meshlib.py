"""Shared by the vehicle mesh tools: where things are, reading a dumped model, colouring and drawing it, measuring it.

Model space is the prefab's: x right, y up, z forward, in metres. A mesh's own space can differ by an offset (see the guide).
Set TBM_GAME or TBM_ASSETS to override the game folder or the work folder.
"""
import colorsys, importlib.util, os, pickle, re, sys, tempfile

import numpy as np
from PIL import Image, ImageDraw

HERE = os.path.dirname(os.path.abspath(__file__))
REPO = os.path.dirname(os.path.dirname(HERE))
MOD = os.path.join(REPO, '7DaysToDie-TunnelBoringMod')
GAME = os.environ.get('TBM_GAME', r'D:\SteamLibrary\steamapps\common\7 Days To Die')
BUNDLES = os.path.join(GAME, 'Data', 'Addressables', 'Standalone', 'automatic_assets_entities')
WORK = os.environ.get('TBM_ASSETS', os.path.join(tempfile.gettempdir(), 'tbm_assets'))

_spec = importlib.util.spec_from_file_location('dump_models', os.path.join(REPO, 'Scripts', 'dump-models.py'))
dump_models = importlib.util.module_from_spec(_spec)
_spec.loader.exec_module(dump_models)
trs, components, shells, view = dump_models.trs, dump_models.components, dump_models.shells, dump_models.view

# rows are screen right, screen down, toward the viewer
VIEWS = dict(
    left=[[0, 0, 1], [0, -1, 0], [-1, 0, 0]],
    right=[[0, 0, -1], [0, -1, 0], [1, 0, 0]],
    front=[[-1, 0, 0], [0, -1, 0], [0, 0, 1]],
    back=[[1, 0, 0], [0, -1, 0], [0, 0, -1]],
    top=[[0, 0, 1], [1, 0, 0], [0, 1, 0]],
    q=[[-0.76, 0, 0.65], [-0.2, -0.95, -0.23], [0.62, 0.3, 0.72]],
)


def work(*parts):
    """A path in the work folder (its folders made)."""
    path = os.path.join(WORK, *parts)
    os.makedirs(os.path.dirname(path), exist_ok=True)
    return path


def load(prefab):
    """The meshes dump_prefab.py saved: dicts of path, mesh, v, t, uv, mats, m, lab (shell per triangle), col (texture colour per triangle)."""
    path = os.path.join(WORK, 'models', prefab + '.pkl')
    if not os.path.exists(path):
        sys.exit('no %s: run  python dump_prefab.py %s  first' % (path, prefab))
    with open(path, 'rb') as f:
        return pickle.load(f)


def mesh(meshes, name):
    """By mesh name, or by the end of its path in the prefab."""
    for m in meshes:
        if m['mesh'] == name or m['path'].endswith(name):
            return m
    sys.exit('no mesh %s; there are: %s' % (name, ', '.join(m['mesh'] for m in meshes)))


def level(m):
    """(which part, level of detail) of a dumped mesh; levels are named _LOD0, LOD1, _1, ... or not at all."""
    g = re.match(r'^(.*?)(?:[_ ]?LOD(\d)|_(\d))?$', m['mesh'], re.I)
    return (m['path'].rsplit('/', 1)[0], g.group(1).lower()), int(g.group(2) or g.group(3) or 0)


def most_detailed(meshes):
    meshes = [m for m in meshes if 'shadow' not in m['mesh'].lower()]
    best = {}
    for m in meshes:
        part, n = level(m)
        best[part] = min(n, best.get(part, n))
    return [m for m in meshes if level(m)[1] == best[level(m)[0]]]


def count(m):
    return int(m['lab'].max()) + 1


def used(m, i):
    """The vertex numbers of shell i."""
    return np.unique(m['t'][m['lab'] == i])


def points(m, i):
    return m['v'][used(m, i)]


def box(m, i):
    p = points(m, i)
    return p.min(0), p.max(0)


def colours(labels):
    """A different colour for each shell."""
    n = int(labels.max()) + 1
    golden = np.array([colorsys.hsv_to_rgb((i * 0.618) % 1, 0.75 if i % 2 else 0.5, 1.0) for i in range(n)]) * 255
    return golden[labels]


def draw(v, t, col, axes, size=(1800, 1200), ids=(), title=None):
    """Draws the triangles; writes each (number, point) of ids at its place."""
    ax = np.array(VIEWS[axes] if isinstance(axes, str) else axes, float)
    seen, t = np.unique(t, return_inverse=True)
    v, t = v[seen], t.reshape(-1, 3)
    im = view(v, t, col, ax, size)
    d = ImageDraw.Draw(im)
    p = v @ ax.T
    lo, hi = p.min(0), p.max(0)
    w, h = size
    k = min((w - 20) / (hi[0] - lo[0]), (h - 30) / (hi[1] - lo[1]))
    for number, at in ids:
        x, y = (ax @ at)[:2]
        x, y = (x - lo[0]) * k + 10, (y - lo[1]) * k + 20
        s = str(number)
        d.rectangle([x - 1, y - 1, x + 6 * len(s) + 1, y + 11], fill='white')
        d.text((x, y), s, fill='black')
    if title:
        d.text((8, 4), title, fill='black')
    return im


def samples(v, triangles, cell_area=1.2e-5, seed=1):
    """Points spread over the triangles, to test parts for passing through each other."""
    rng = np.random.default_rng(seed)
    out = []
    for a, b, c in v[triangles]:
        k = int(np.linalg.norm(np.cross(b - a, c - a)) / 2 / cell_area) + 3
        r = rng.random((k, 2))
        over = r.sum(1) > 1
        r[over] = 1 - r[over]
        out.append(a + np.outer(r[:, 0], b - a) + np.outer(r[:, 1], c - a))
    return np.vstack(out)


def cells(pts, size=0.005):
    """The grid cells the points fill: intersect two of these sets to find an overlap. Fast enough where all-pairs distances are not."""
    return set(map(tuple, np.floor(pts / size).astype(int)))


def gap(v, m, a, b):
    """Closest distance between shells a and b with the vertices at v: a joint that should stay joined must not open."""
    return float(np.sqrt(((v[used(m, a)][:, None] - v[used(m, b)][None]) ** 2).sum(2).min()))
