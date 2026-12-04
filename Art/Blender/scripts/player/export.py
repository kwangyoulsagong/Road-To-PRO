"""glb·JSON 내보내기 (specs/043). 옵션을 전부 명시한다. JSON은 키 정렬·소수 6자리 (044 규칙)."""
import json
import math
import os

import bpy

REFERENCE_BLENDER = "5.1.1"


def check_version():
    v = ".".join(str(x) for x in bpy.app.version)
    if v != REFERENCE_BLENDER:
        print(f"[player] 경고: Blender {v} — 기준 {REFERENCE_BLENDER}와 달라 결과 해시가 다를 수 있다")
    return v


def write_glb(path):
    os.makedirs(os.path.dirname(os.path.abspath(path)), exist_ok=True)
    bpy.ops.export_scene.gltf(
        filepath=path, export_format="GLB", export_yup=True, export_apply=False,
        export_texcoords=True, export_normals=True, export_tangents=False,
        export_materials="EXPORT", export_image_format="NONE",
        export_cameras=False, export_lights=False, export_extras=False,
        export_animations=True, export_animation_mode="NLA_TRACKS", export_frame_range=False,
        export_force_sampling=True, export_frame_step=1, export_optimize_animation_size=False,
        export_skins=True, export_all_influences=False, export_def_bones=False,
        export_morph=True, export_morph_normal=False,
        use_selection=False, use_visible=False, use_renderable=False, export_copyright="",
    )


REDUCE_ROT_DEG = 0.25   # 060 T24b: 키를 지워도 되는 회전 오차 (도, slerp 기준)
REDUCE_POS = 0.001      # 060 T24b: 위치·크기 오차 (m)


def _slerp(a, b, u):
    dot = sum(x * y for x, y in zip(a, b))
    if dot < 0.0:
        b = tuple(-x for x in b)
        dot = -dot
    if dot > 0.9995:
        r = tuple(x + (y - x) * u for x, y in zip(a, b))
    else:
        th = math.acos(min(1.0, dot))
        s = math.sin(th)
        r = tuple((math.sin((1.0 - u) * th) * x + math.sin(u * th) * y) / s for x, y in zip(a, b))
    ln = math.sqrt(sum(x * x for x in r)) or 1.0
    return tuple(x / ln for x in r)


def _key_error(path, a, b, u, v):
    if path == "rotation":
        q = _slerp(a, b, u)
        dot = abs(sum(x * y for x, y in zip(q, v)))
        return math.degrees(2.0 * math.acos(min(1.0, dot)))
    r = tuple(x + (y - x) * u for x, y in zip(a, b))
    return math.sqrt(sum((x - y) ** 2 for x, y in zip(r, v)))


def _reduce_keys(t, v, path, keep):
    """직선 보간(회전은 glTF LINEAR = slerp)으로 원래 값을 오차 한도 안에서 되살리는 키만 지운다 (Ramer–Douglas–Peucker).
    처음·끝과 keep 프레임은 남긴다. 결정론: 동률은 앞 키, 순서는 시간 순."""
    n = len(t)
    keepset = {0, n - 1} | {k for k in keep if 0 <= k < n}
    out = set(keepset)
    ks = sorted(keepset)
    stack = [(ks[i], ks[i + 1]) for i in range(len(ks) - 1)]
    eps = REDUCE_ROT_DEG if path == "rotation" else REDUCE_POS
    while stack:
        i, j = stack.pop()
        if j - i < 2:
            continue
        worst, wk = -1.0, -1
        for k in range(i + 1, j):
            e = _key_error(path, v[i], v[j], (t[k] - t[i]) / (t[j] - t[i]), v[k])
            if e > worst:
                worst, wk = e, k
        if worst > eps:
            out.add(wk)
            stack.append((i, wk))
            stack.append((wk, j))
    return sorted(out)


def reduce_animation_keys(path, keep_frames):
    """060 T24b (AC-14 클립 메모리 +15%): glb에서 keep_frames에 이름이 있는 애니메이션의 채널마다 키를 오차 한도
    (REDUCE_ROT_DEG·REDUCE_POS) 안에서 줄인다. keep_frames = {애니메이션 이름: 남길 프레임 번호들(정점·접촉 등)}.
    export_force_sampling이 매 프레임 샘플링해 정점 정지 구간·움직이지 않는 뼈의 키가 그대로 남던 것을 덜어 낸다.
    새 accessor를 버퍼 뒤에 붙이고, 안 쓰게 된 것은 strip_animation_channels(path, [])로 정리한다."""
    import struct
    with open(path, "rb") as f:
        data = f.read()
    ln, _ = struct.unpack_from("<II", data, 12)
    js = json.loads(data[20:20 + ln])
    off = 20 + ln
    bln, _ = struct.unpack_from("<II", data, off)
    binbuf = bytearray(data[off + 8:off + 8 + bln])
    width = {"SCALAR": 1, "VEC3": 3, "VEC4": 4}

    def read(ai):
        a = js["accessors"][ai]
        bv = js["bufferViews"][a["bufferView"]]
        n = width[a["type"]]
        start = bv.get("byteOffset", 0) + a.get("byteOffset", 0)
        vals = struct.unpack_from("<%df" % (a["count"] * n), binbuf, start)
        return [tuple(vals[i * n:(i + 1) * n]) for i in range(a["count"])]

    def append(values, typ, minmax):
        while len(binbuf) % 4:
            binbuf.append(0)
        flat = [x for v in values for x in v]
        js["bufferViews"].append({"buffer": 0, "byteOffset": len(binbuf), "byteLength": 4 * len(flat)})
        binbuf.extend(struct.pack("<%df" % len(flat), *flat))
        acc = {"bufferView": len(js["bufferViews"]) - 1, "componentType": 5126, "count": len(values), "type": typ}
        if minmax:
            acc["min"] = [min(v[i] for v in values) for i in range(width[typ])]
            acc["max"] = [max(v[i] for v in values) for i in range(width[typ])]
        js["accessors"].append(acc)
        return len(js["accessors"]) - 1

    for anim in js.get("animations", []):
        if anim.get("name") not in keep_frames:
            continue
        keep = keep_frames[anim["name"]]
        new_samplers = []
        for ch in anim["channels"]:
            smp = anim["samplers"][ch["sampler"]]
            t = [x[0] for x in read(smp["input"])]
            v = read(smp["output"])
            kept = _reduce_keys(t, v, ch["target"]["path"], keep)
            typ = js["accessors"][smp["output"]]["type"]
            new_samplers.append({"input": append([(t[k],) for k in kept], "SCALAR", True),
                                 "interpolation": smp.get("interpolation", "LINEAR"),
                                 "output": append([v[k] for k in kept], typ, False)})
            ch["sampler"] = len(new_samplers) - 1
        anim["samplers"] = new_samplers
    js["buffers"][0]["byteLength"] = len(binbuf)
    jb = json.dumps(js, separators=(",", ":"), ensure_ascii=False).encode("utf-8")
    while len(jb) % 4:
        jb += b" "
    while len(binbuf) % 4:
        binbuf.append(0)
    out = struct.pack("<III", 0x46546C67, 2, 12 + 8 + len(jb) + 8 + len(binbuf))
    out += struct.pack("<II", len(jb), 0x4E4F534A) + jb + struct.pack("<II", len(binbuf), 0x004E4942) + bytes(binbuf)
    with open(path, "wb") as f:
        f.write(out)
    strip_animation_channels(path, [])


def strip_animation_channels(path, node_names):
    """062: glb에서 지정 노드(손가락 뼈)를 가리키는 애니메이션 채널·샘플러를 지우고, 안 쓰게 된 accessor·bufferView를
    빼서 버퍼를 다시 묶는다. export_force_sampling은 키 없는 뼈까지 매 프레임 샘플링해 클립 메모리가 2배가 된다(T11 측정).
    결정론: 입력 순서 그대로 복사."""
    import struct
    with open(path, "rb") as f:
        data = f.read()
    ln, _ = struct.unpack_from("<II", data, 12)
    js = json.loads(data[20:20 + ln])
    off = 20 + ln
    bln, _ = struct.unpack_from("<II", data, off)
    binbuf = data[off + 8:off + 8 + bln]
    drop_nodes = {i for i, n in enumerate(js["nodes"]) if n.get("name") in set(node_names)}
    for anim in js.get("animations", []):
        keep_ch = [c for c in anim["channels"] if c["target"].get("node") not in drop_nodes]
        used = sorted({c["sampler"] for c in keep_ch})
        remap = {o: i for i, o in enumerate(used)}
        anim["samplers"] = [anim["samplers"][o] for o in used]
        for c in keep_ch:
            c["sampler"] = remap[c["sampler"]]
        anim["channels"] = keep_ch
    # 쓰이는 accessor 모으기 (메시·스킨·애니메이션)
    used_acc = set()
    for m in js.get("meshes", []):
        for pr in m["primitives"]:
            used_acc.update(pr["attributes"].values())
            if "indices" in pr:
                used_acc.add(pr["indices"])
            for t in pr.get("targets", []):
                used_acc.update(t.values())
    for sk in js.get("skins", []):
        if "inverseBindMatrices" in sk:
            used_acc.add(sk["inverseBindMatrices"])
    for anim in js.get("animations", []):
        for smp in anim["samplers"]:
            used_acc.update((smp["input"], smp["output"]))
    acc_order = sorted(used_acc)
    acc_map = {o: i for i, o in enumerate(acc_order)}
    bvs = set()
    for a in acc_order:
        ac = js["accessors"][a]
        if "bufferView" in ac:
            bvs.add(ac["bufferView"])
        if "sparse" in ac:  # 모프 타깃은 sparse — indices·values가 bufferView를 따로 가리킨다
            bvs.add(ac["sparse"]["indices"]["bufferView"])
            bvs.add(ac["sparse"]["values"]["bufferView"])
    used_bv = sorted(bvs)
    bv_map = {o: i for i, o in enumerate(used_bv)}
    new_bin = bytearray()
    new_bv = []
    for o in used_bv:
        bv = dict(js["bufferViews"][o])
        start = bv.get("byteOffset", 0)
        chunk = binbuf[start:start + bv["byteLength"]]
        while len(new_bin) % 4:
            new_bin += b"\x00"
        bv["byteOffset"] = len(new_bin)
        new_bin += chunk
        new_bv.append(bv)
    while len(new_bin) % 4:
        new_bin += b"\x00"
    accs = []
    for o in acc_order:
        a = dict(js["accessors"][o])
        if "bufferView" in a:
            a["bufferView"] = bv_map[a["bufferView"]]
        if "sparse" in a:
            sp = json.loads(json.dumps(a["sparse"]))
            sp["indices"]["bufferView"] = bv_map[sp["indices"]["bufferView"]]
            sp["values"]["bufferView"] = bv_map[sp["values"]["bufferView"]]
            a["sparse"] = sp
        accs.append(a)
    js["accessors"] = accs
    js["bufferViews"] = new_bv
    js["buffers"][0]["byteLength"] = len(new_bin)
    for m in js.get("meshes", []):
        for pr in m["primitives"]:
            pr["attributes"] = {k: acc_map[v] for k, v in pr["attributes"].items()}
            if "indices" in pr:
                pr["indices"] = acc_map[pr["indices"]]
            if "targets" in pr:
                pr["targets"] = [{k: acc_map[v] for k, v in t.items()} for t in pr["targets"]]
    for sk in js.get("skins", []):
        if "inverseBindMatrices" in sk:
            sk["inverseBindMatrices"] = acc_map[sk["inverseBindMatrices"]]
    for anim in js.get("animations", []):
        for smp in anim["samplers"]:
            smp["input"], smp["output"] = acc_map[smp["input"]], acc_map[smp["output"]]
    jb = json.dumps(js, separators=(",", ":"), ensure_ascii=False).encode("utf-8")
    while len(jb) % 4:
        jb += b" "
    out = struct.pack("<III", 0x46546C67, 2, 12 + 8 + len(jb) + 8 + len(new_bin))
    out += struct.pack("<II", len(jb), 0x4E4F534A) + jb + struct.pack("<II", len(new_bin), 0x004E4942) + bytes(new_bin)
    with open(path, "wb") as f:
        f.write(out)


def _norm(v):
    if isinstance(v, float):
        if math.isnan(v) or math.isinf(v):
            raise ValueError("JSON에 NaN/Inf")
        r = round(v, 6)
        return 0.0 if r == 0 else r
    if isinstance(v, dict):
        return {k: _norm(x) for k, x in v.items()}
    if isinstance(v, (list, tuple)):
        return [_norm(x) for x in v]
    return v


def write_json(path, data):
    with open(path, "w", encoding="utf-8", newline="\n") as f:
        json.dump(_norm(data), f, ensure_ascii=False, sort_keys=True, indent=1)
        f.write("\n")
