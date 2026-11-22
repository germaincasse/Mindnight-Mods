"""Dump GameObject hierarchies (scene roots or prefabs) with UI details.
usage: dump_tree.py <Data dir> <file name e.g. level3 or sharedassets3.assets> <out.txt> [rootNameFilter]
"""
import sys, os, UnityPy
from UnityPy.helpers.TypeTreeGenerator import TypeTreeGenerator

data, fname, out = sys.argv[1], sys.argv[2], sys.argv[3]
root_filter = sys.argv[4] if len(sys.argv) > 4 else None

env = UnityPy.load(data)
class FixedGen(TypeTreeGenerator):
    def get_nodes(self, assembly, fullname):
        nodes = super().get_nodes(assembly, fullname)
        for n in nodes:
            if n.m_Level == 1 and n.m_Name == "m_Enabled":
                n.m_MetaFlag = (n.m_MetaFlag or 0) | 0x4000
        return nodes


g = FixedGen("2019.4.31f1")
g.load_local_dll_folder(os.path.join(data, "Managed"))
env.typetree_generator = g

target = None
for name, f in env.files.items():
    if os.path.basename(name) == fname:
        target = f
        break
if target is None:
    print("file not found", fname)
    sys.exit(1)


def safe(fn, default=None):
    try:
        return fn()
    except Exception:
        return default


def deref(pptr, af):
    if pptr is None or getattr(pptr, "path_id", getattr(pptr, "m_PathID", 0)) == 0:
        return None
    return pptr.deref_parse_as_object(af)


def ref_name(pptr, af):
    try:
        o = deref(pptr, af)
        if o is None:
            return None
        return getattr(o, "m_Name", None) or "?"
    except Exception:
        return "<unres>"


def v2(v):
    return f"({v.x:.0f},{v.y:.0f})"


def v2f(v):
    return f"({v.x:.2f},{v.y:.2f})"


def col(c):
    return f"#{int(c.r*255):02X}{int(c.g*255):02X}{int(c.b*255):02X}{int(c.a*255):02X}" if c is not None else ""


def comp_desc(c):
    t = c.type.name
    af = c.assets_file
    if t == "MonoBehaviour":
        mb = c.read()
        cls = safe(lambda: deref(mb.m_Script, af).m_ClassName, "?")
        extra = ""
        if cls == "Image":
            extra = f" spr={ref_name(mb.m_Sprite, af)} col={col(safe(lambda: mb.m_Color))} type={safe(lambda: mb.m_Type)} ray={safe(lambda: mb.m_RaycastTarget)}"
        elif cls == "RawImage":
            extra = f" tex={ref_name(mb.m_Texture, af)}"
        elif cls == "Text":
            fd = mb.m_FontData
            extra = f" font={ref_name(fd.m_Font, af)} size={safe(lambda: fd.m_FontSize)} col={col(safe(lambda: mb.m_Color))} text={safe(lambda: mb.m_Text, '')[:50]!r}"
        elif cls in ("TextMeshProUGUI", "TextMeshPro"):
            extra = f" tmpfont={ref_name(mb.m_fontAsset, af)} size={safe(lambda: mb.m_fontSize)} col={col(safe(lambda: mb.m_fontColor))} text={safe(lambda: mb.m_text, '')[:50]!r}"
        elif cls == "Button" or cls == "Toggle":
            st = safe(lambda: mb.m_SpriteState)
            if st is not None:
                extra = f" hl={ref_name(st.m_HighlightedSprite, af)} pr={ref_name(st.m_PressedSprite, af)}"
        return f"{cls}{extra}"
    if t == "Canvas":
        cv = c.read()
        return f"Canvas mode={safe(lambda: cv.m_RenderMode)} sort={safe(lambda: cv.m_SortingOrder)}"
    if t in ("Transform", "RectTransform", "CanvasRenderer"):
        return None
    return t


def go_line(go, tr_obj):
    comps = []
    for cp in safe(lambda: go.m_Component, []):
        pptr = cp.component if hasattr(cp, "component") else cp[1]
        c = safe(lambda: pptr.deref(go.assets_file) if hasattr(go, "assets_file") else None)
        if c is None:
            c = safe(lambda: pptr.deref(tr_obj.assets_file))
        if c is None:
            continue
        d = safe(lambda: comp_desc(c), "ERR")
        if d:
            comps.append(d)
    rt = ""
    if tr_obj.type.name == "RectTransform":
        r = tr_obj.read()
        rt = f" [aMin{v2f(r.m_AnchorMin)} aMax{v2f(r.m_AnchorMax)} pos{v2(r.m_AnchoredPosition)} size{v2(r.m_SizeDelta)} piv{v2f(r.m_Pivot)} sc({r.m_LocalScale.x:.2f},{r.m_LocalScale.y:.2f})]"
    active = "" if safe(lambda: go.m_IsActive, True) else " (inactive)"
    return f"{go.m_Name}{active}{rt} :: " + " | ".join(comps)


lines = []


def walk(tr_obj, depth):
    tr = tr_obj.read()
    go = tr.m_GameObject.deref_parse_as_object(tr_obj.assets_file)
    lines.append("  " * depth + go_line(go, tr_obj))
    for ch in tr.m_Children:
        cobj = safe(lambda: ch.deref(tr_obj.assets_file))
        if cobj is None:
            continue
        walk(cobj, depth + 1)


roots = []
for o in target.objects.values():
    if o.type.name in ("Transform", "RectTransform"):
        t = o.read()
        if t.m_Father.path_id == 0:
            roots.append(o)

for r in roots:
    go = r.read().m_GameObject.deref_parse_as_object(r.assets_file)
    if root_filter and root_filter != go.m_Name:
        continue
    walk(r, 0)

with open(out, "w", encoding="utf-8") as f:
    f.write("\n".join(lines))
print("roots", len(roots), "lines", len(lines))

