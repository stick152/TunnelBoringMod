"""Reads a prefab from the game's bundles into the work folder, every mesh split into its shells.

usage: dump_prefab.py <PrefabName> [--no-pictures]
       dump_prefab.py --find <text>          which prefabs are there, and in which bundle
e.g.   dump_prefab.py VMotorcycleP    dump_prefab.py busPrefab    dump_prefab.py excavatorPrefab
A block's model is the "Model" property of the block in Data\\Config\\blocks.xml; an entity's is "Prefab" in entityclasses.xml.
Every bundle is searched, vehicles.bundle first.

Writes models/<name>.pkl (read with meshlib.load), <name>/tree.txt, <name>/shells.txt, and for each most detailed mesh
<name>/<mesh>_ids.png (a colour and number per shell) and <name>/<mesh>_texture.png (the game's own texture).
"""
import argparse, glob, os, pickle, re, sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import numpy as np
import UnityPy
from PIL import Image
from UnityPy.helpers.MeshHelper import MeshHandler

import meshlib as ml

parser = argparse.ArgumentParser()
parser.add_argument('prefab', nargs='?')
parser.add_argument('--find')
parser.add_argument('--no-pictures', action='store_true')
args = parser.parse_args()

if not args.prefab and not args.find:
    parser.error('a prefab name, or --find <text>')
bundles = sorted(glob.glob(os.path.join(ml.BUNDLES, '*.bundle')), key=lambda b: (os.path.basename(b) != 'vehicles.bundle', b))
if not bundles:
    sys.exit('no bundles in %s (set TBM_GAME)' % ml.BUNDLES)
found = []
for bundle in bundles:
    env = UnityPy.load(bundle)
    for path, obj in env.container.items():
        if not path.lower().endswith('.prefab') or obj.type.name != 'GameObject':
            continue
        name = os.path.basename(path)[:-7]
        if args.find and args.find.lower() in name.lower():
            print('%-45s %s' % (name, os.path.basename(bundle)))
        elif not args.find and path.lower().endswith(('/' + args.prefab + '.prefab').lower()):
            found.append(obj)
    if found:
        break
if args.find:
    sys.exit(0)
if not found:
    sys.exit('no prefab %s in any bundle; try --find' % args.prefab)
tree, meshes, textures = [], [], {}


def texture_of(material):
    """The material's colour picture, rows bottom to top as UVs count them."""
    for name, slot in material.m_SavedProperties.m_TexEnvs:
        if str(name) in ('_MainTex', '_BaseMap', '_BaseColorMap', '_Albedo', '_AlbedoMap', '_Diffuse') and slot.m_Texture:
            key = slot.m_Texture.path_id
            if key not in textures:
                textures[key] = np.array(slot.m_Texture.read().image.convert('RGB'))[::-1]
            return textures[key]
    return None


def walk(go, parent, path, depth):
    tr = mf = mr = None
    kinds = []
    for kind, ptr in ml.components(go):
        kinds.append(kind)
        if kind == 'Transform':
            tr = ptr.read()
        elif kind == 'MeshFilter':
            mf = ptr.read()
        elif kind == 'SkinnedMeshRenderer':
            mf = ptr.read()
            mr = mf
        elif kind == 'MeshRenderer':
            mr = ptr.read()
    m = np.eye(4) if depth == 0 else parent @ ml.trs(tr)
    here = path + '/' + go.m_Name if depth else ''
    line = '  ' * depth + go.m_Name + ('' if go.m_IsActive else ' (off)') + '  @' + str(np.round(m[:3, 3], 3).tolist())
    extra = [k for k in kinds if k not in ('Transform', 'MeshFilter', 'MeshRenderer')]
    mesh = None
    if mf is not None and mf.m_Mesh:
        try:
            mesh = mf.m_Mesh.read()
            h = MeshHandler(mesh)
            h.process()
        except Exception:
            mesh = None
            line += '  [builtin mesh]'
    if mesh is not None:
        v = np.array(h.m_Vertices, dtype=float)[:, :3] @ m[:3, :3].T + m[:3, 3]
        subs = [np.array(s, dtype=int).reshape(-1, 3) for s in h.get_triangles()]
        mats, pictures = [], []
        for a in (mr.m_Materials if mr is not None else []):
            try:
                material = a.read()
                mats.append(material.m_Name)
                pictures.append(texture_of(material))
            except Exception:
                mats.append('?')
                pictures.append(None)
        t = np.vstack(subs)
        lab = ml.shells(v, t)
        uv = np.array(h.m_UV0, dtype=float)[:, :2] if h.m_UV0 is not None else None
        col = np.full((len(t), 3), 150.0)
        first = 0
        for k, sub in enumerate(subs):
            picture = pictures[k] if k < len(pictures) else None
            if uv is not None and picture is not None:
                c = uv[sub].mean(1) % 1.0
                tall, wide = picture.shape[:2]
                col[first:first + len(sub)] = picture[(c[:, 1] * (tall - 1)).astype(int), (c[:, 0] * (wide - 1)).astype(int)]
            first += len(sub)
        line += f'  [{mesh.m_Name}: {len(t)} t, {lab.max() + 1} shells, {mats}] {np.round(v.min(0), 2).tolist()}..{np.round(v.max(0), 2).tolist()}'
        meshes.append(dict(path=here, mesh=mesh.m_Name, v=v, t=t, uv=uv, mats=mats, m=m, lab=lab, col=col))
    if extra:
        line += '  ' + ','.join(extra)
    tree.append(line)
    for child in tr.m_Children:
        walk(child.read().m_GameObject.read(), m, here, depth + 1)


for obj in found:
    walk(obj.read(), np.eye(4), '', 0)

with open(ml.work(args.prefab, 'tree.txt'), 'w') as f:
    f.write('\n'.join(tree))
with open(ml.work('models', args.prefab + '.pkl'), 'wb') as f:
    pickle.dump(meshes, f)

# the most detailed level each part has: some start at LOD1, some are named only "LOD0"
top = ml.most_detailed(meshes)
listing = []
for m in top:
    listing.append('== %s (%s): %d shells' % (m['mesh'], m['path'], ml.count(m)))
    ids = []
    for i in range(ml.count(m)):
        lo, hi = ml.box(m, i)
        tris = int((m['lab'] == i).sum())
        listing.append('%3d %5d t  centre %s  size %s' % (i, tris, np.round((lo + hi) / 2, 3).tolist(), np.round(hi - lo, 3).tolist()))
        if (hi - lo).max() > 0.04 or ml.count(m) < 100:
            ids.append((i, (lo + hi) / 2))
    if args.no_pictures:
        continue
    for suffix, col, numbers in (('ids', ml.colours(m['lab']), ids), ('texture', m['col'], ())):
        sheet = Image.new('RGB', (2400, 1600), 'white')
        for k, name in enumerate(('left', 'right', 'q', 'top')):
            sheet.paste(ml.draw(m['v'], m['t'], col, name, (1200, 800), numbers, m['mesh'] + ' ' + name), ((k % 2) * 1200, (k // 2) * 800))
        sheet.save(ml.work(args.prefab, '%s_%s.png' % (m['mesh'], suffix)))
with open(ml.work(args.prefab, 'shells.txt'), 'w') as f:
    f.write('\n'.join(listing))

print('%s: %d nodes, %d meshes (%d most detailed) -> %s' % (args.prefab, len(tree), len(meshes), len(top), os.path.join(ml.WORK, args.prefab)))
