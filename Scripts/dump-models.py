"""Dumps vehicle prefabs from the game's bundles: hierarchy, mesh shells, and a colour-per-shell picture.
usage: dump.py <bundle> <outdir> [name-substring ...]"""
import colorsys, json, os, re, sys
import numpy as np
import UnityPy
from PIL import Image, ImageDraw
from UnityPy.helpers.MeshHelper import MeshHandler


def trs(t):
    p, q, s = t.m_LocalPosition, t.m_LocalRotation, t.m_LocalScale
    x, y, z, w = q.x, q.y, q.z, q.w
    r = np.array([[1 - 2 * (y * y + z * z), 2 * (x * y - z * w), 2 * (x * z + y * w)],
                  [2 * (x * y + z * w), 1 - 2 * (x * x + z * z), 2 * (y * z - x * w)],
                  [2 * (x * z - y * w), 2 * (y * z + x * w), 1 - 2 * (x * x + y * y)]])
    m = np.eye(4)
    m[:3, :3] = r * np.array([s.x, s.y, s.z])
    m[:3, 3] = (p.x, p.y, p.z)
    return m


def components(go):
    for c in go.m_Component:
        ptr = c.component
        try:
            yield ptr.deref().type.name, ptr
        except Exception:
            pass


def walk(go, parent, depth, tree, meshes, root=True, owner=0):
    tr = mf = skin = None
    kinds = []
    for kind, ptr in components(go):
        kinds.append(kind)
        if kind in ("Transform", "RectTransform"):
            tr = ptr.read()
        elif kind == "MeshFilter":
            mf = ptr.read()
        elif kind == "SkinnedMeshRenderer":
            skin = ptr.read()
    m = parent if root else parent @ trs(tr)
    line = "  " * depth + go.m_Name
    extra = [k for k in kinds if k not in ("Transform", "MeshFilter", "MeshRenderer")]
    src = mf or skin
    if src is not None and src.m_Mesh:
        try:
            mesh = src.m_Mesh.read()
            h = MeshHandler(mesh)
            h.process()
            v = np.array(h.m_Vertices, dtype=float)[:, :3]
            tris = [np.array(s, dtype=int).reshape(-1, 3) for s in h.get_triangles()]
            v = v @ m[:3, :3].T + m[:3, 3]
            meshes.append((go.m_Name, owner, v, np.vstack(tris), len(tris)))
            line += f"  [mesh {mesh.m_Name}: {len(v)} v, {sum(map(len, tris))} t, {len(tris)} mat" + (f", {len(skin.m_Bones)} bones" if skin else "") + "]"
        except Exception as e:
            line += f"  [mesh failed: {e}]"
    if extra:
        line += "  " + ",".join(extra)
    tree.append(line)
    for child in tr.m_Children:
        walk(child.read().m_GameObject.read(), m, depth + 1, tree, meshes, False, go.object_reader.path_id)


def shells(v, t):
    _, weld = np.unique(np.round(v / 0.001).astype(np.int64), axis=0, return_inverse=True)
    weld = weld.reshape(-1)
    up = list(range(weld.max() + 1))

    def find(a):
        while up[a] != a:
            up[a] = up[up[a]]
            a = up[a]
        return a

    wt = weld[t]
    for a, b, c in wt.tolist():
        ra = find(a)
        up[find(b)] = ra
        up[find(c)] = ra
    label = np.array([find(a) for a in wt[:, 0].tolist()])
    keys, label = np.unique(label, return_inverse=True)
    order = np.argsort(-np.bincount(label))
    rank = np.empty_like(order)
    rank[order] = np.arange(len(order))
    return rank[label.reshape(-1)]


def raster(img, depth, pts, z, colour):
    h, w = depth.shape
    for tri, tz, col in zip(pts, z, colour):
        x0, y0 = np.floor(tri.min(0)).astype(int)
        x1, y1 = np.ceil(tri.max(0)).astype(int)
        x0, y0, x1, y1 = max(x0, 0), max(y0, 0), min(x1, w - 1), min(y1, h - 1)
        if x1 < x0 or y1 < y0:
            continue
        xs, ys = np.meshgrid(np.arange(x0, x1 + 1), np.arange(y0, y1 + 1))
        (ax, ay), (bx, by), (cx, cy) = tri
        d = (by - cy) * (ax - cx) + (cx - bx) * (ay - cy)
        if abs(d) < 1e-9:
            continue
        l0 = ((by - cy) * (xs - cx) + (cx - bx) * (ys - cy)) / d
        l1 = ((cy - ay) * (xs - cx) + (ax - cx) * (ys - cy)) / d
        l2 = 1 - l0 - l1
        inside = (l0 >= -1e-6) & (l1 >= -1e-6) & (l2 >= -1e-6)
        zz = l0 * tz[0] + l1 * tz[1] + l2 * tz[2]
        sub = depth[y0:y1 + 1, x0:x1 + 1]
        hit = inside & (zz > sub)
        sub[hit] = zz[hit]
        img[y0:y1 + 1, x0:x1 + 1][hit] = col


def view(v, t, col, axes, size, keep=None):
    """axes: rows are screen right, screen down, toward viewer."""
    p = v @ np.array(axes, dtype=float).T
    if keep is not None:
        sel = keep(v[t].mean(1))
        t, col = t[sel], col[sel]
    w, h = size
    lo, hi = p.min(0), p.max(0)
    k = min((w - 20) / (hi[0] - lo[0]), (h - 30) / (hi[1] - lo[1]))
    xy = (p[:, :2] - lo[:2]) * k + (10, 20)
    tri = v[t]
    n = np.cross(tri[:, 1] - tri[:, 0], tri[:, 2] - tri[:, 0])
    n /= np.linalg.norm(n, axis=1, keepdims=True) + 1e-12
    light = np.array((0.4, 0.8, 0.45))
    shade = 0.45 + 0.55 * np.abs(n @ (light / np.linalg.norm(light)))
    img = np.full((h, w, 3), 255, np.uint8)
    depth = np.full((h, w), -1e18)
    raster(img, depth, xy[t], p[t, 2], (col * shade[:, None]).astype(np.uint8))
    return Image.fromarray(img)


def picture(name, v, t, label, path):
    golden = [colorsys.hsv_to_rgb((i * 0.618) % 1, 0.75 if i % 2 else 0.5, 1.0) for i in range(label.max() + 1)]
    golden[0] = (0.7, 0.7, 0.7)
    col = np.array(golden)[label] * 255
    c = np.cross((0.65, 0, -0.76), (0, 1, 0))
    mid = (v.min(0) + v.max(0)) / 2
    height = v[:, 1].max() - v[:, 1].min()
    cut = v[:, 1].min() + height * 0.55
    panels = [
        ("left side (+z right)", [[0, 0, 1], [0, -1, 0], [-1, 0, 0]], None),
        ("front-right 3/4", [[-0.76, 0, 0.65], [-0.2, -0.95, -0.23], [0.62, 0.3, 0.72]], None),
        ("top (+z right, +x down)", [[0, 0, 1], [1, 0, 0], [0, 1, 0]], None),
        ("front (+x left)", [[-1, 0, 0], [0, -1, 0], [0, 0, 1]], None),
        ("cutaway: right half, seen from left", [[0, 0, 1], [0, -1, 0], [-1, 0, 0]], lambda m: m[:, 0] > mid[0]),
        ("cut below 55% height, from above", [[0, 0, 1], [1, 0, 0], [0, 1, 0]], lambda m: m[:, 1] < cut),
    ]
    sheet = Image.new("RGB", (1600, 1500), "white")
    for i, (title, axes, keep) in enumerate(panels):
        im = view(v, t, col, axes, (800, 500), keep)
        ImageDraw.Draw(im).text((8, 4), f"{name}: {title}", fill="black")
        sheet.paste(im, ((i % 2) * 800, (i // 2) * 500))
    sheet.save(path)


def main(bundle, out, wanted):
    os.makedirs(out, exist_ok=True)
    env = UnityPy.load(bundle)
    for path, obj in sorted(env.container.items(), key=lambda kv: kv[0]):
        if not path.lower().endswith(".prefab") or obj.type.name != "GameObject":
            continue
        name = os.path.basename(path)[:-7]
        if wanted and not any(w.lower() in name.lower() for w in wanted):
            continue
        tree, meshes = [], []
        try:
            walk(obj.read(), np.eye(4), 0, tree, meshes)
        except Exception as e:
            print(name, "FAILED", e)
            continue
        # keep the most detailed level of each part (many start at LOD1, some are numbered _1 _2 _3)
        def level(m):
            g = re.match(r"^(.*?)(?:[_ ]?LOD(\d)|_(\d))?$", m[0], re.I)
            return (m[1], g.group(1).lower()), int(g.group(2) or g.group(3) or 0)
        meshes = [m for m in meshes if "shadow" not in m[0].lower()]
        best = {}
        for m in meshes:
            k, n = level(m)
            best[k] = min(n, best.get(k, n))
        lod0 = [m for m in meshes if level(m)[1] == best[level(m)[0]]]
        if not lod0:
            print(name, "no meshes")
            continue
        base = 0
        vs, ts = [], []
        for _, _, v, t, _ in lod0:
            vs.append(v)
            ts.append(t + base)
            base += len(v)
        v, t = np.vstack(vs), np.vstack(ts)
        label = shells(v, t)
        pieces = []
        for i in range(label.max() + 1):
            p = v[np.unique(t[label == i])]
            pieces.append({"n": i, "tris": int((label == i).sum()), "lo": p.min(0).round(3).tolist(), "hi": p.max(0).round(3).tolist()})
        with open(os.path.join(out, name + ".json"), "w") as f:
            json.dump({"path": path, "tree": tree, "used": [m[0] for m in lod0], "pieces": pieces}, f)
        picture(name, v, t, label, os.path.join(out, name + ".png"))
        size = (v.max(0) - v.min(0)).round(2).tolist()
        big = sum(p["tris"] >= 50 for p in pieces)
        print(f"{name}: {len(t)} tris, {len(pieces)} shells ({big} with 50+), size {size}, used {[m[0] for m in lod0][:6]}", flush=True)


if __name__ == "__main__":
    main(sys.argv[1], sys.argv[2], sys.argv[3:])
