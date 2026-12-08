"""선수 모델·리그·클립·텍스처 생성 (specs/043, 056: MPFB2 CC0 기준 선수). 스크립트가 원본, 산출물은 손으로 고치지 않는다.

실행: /Applications/Blender.app/Contents/MacOS/Blender --background --factory-startup --python Art/Blender/scripts/gen_player.py -- \
        --out <폴더> [--lods 0,1,2] [--clips all|id,id,...] [--seed 0] [--no-preview]
산출물(<폴더>):
  player.glb            Player_LOD0..2·Hair_<스타일>_LOD0..2·Head_Closeup(스킨·셰이프키) + PlayerRig + 클립(NLA 트랙)
  player.face.json      얼굴 축·수염·랜드마크 (specs/056 FR-22, Unity FaceGenerator·FaceLandmarks)
  player.clips.json     클립 태그 (FR-32), 062 handPose·pelvisAccel(30 Hz 골반 가속도)
  player.gait-metrics.json / player.gait-reference.json  055 형태 지표·연구 기준 스틱 피겨 (FR-70·71)
  player.layout.json    뼈대·UV 영역·번호/이름 영역·검사 요약
  Textures/*.png        키트 마스크 6종·원단 노말·몸(얼굴 8종·피부·머리카락)
  player.preview-lineup.png, player.preview-heads.png, player.preview-poses.png  (--no-preview면 없음)
종료 코드: 0 성공, 2 인자 오류, 3 검사 실패, 4 MPFB2 없음(specs/056 FR-03), 1 예외. 실패하면 --out에 아무것도 남기지 않는다(임시 폴더에서 만든 뒤 옮김).
"""
import argparse
import json
import os
import shutil
import sys
import tempfile
import time

HERE = os.path.dirname(os.path.abspath(__file__))
if HERE not in sys.path:
    sys.path.insert(0, HERE)


class ParamError(Exception):
    pass


class _Parser(argparse.ArgumentParser):
    def error(self, message):
        raise ParamError(message)


def parse(argv):
    ap = _Parser(prog="gen_player", add_help=False)
    ap.add_argument("--out", required=True)
    ap.add_argument("--lods", default="0,1,2")
    ap.add_argument("--clips", default="all")
    ap.add_argument("--seed", default="0")
    ap.add_argument("--no-preview", action="store_true")
    # 093 FR-10 K3: 무거운 관통 검사(penetration·kitMotion·suit)를 건너뛴다 — 같은 생성기를 다른 시드로 다시 볼 때만(art 시드 비교)
    ap.add_argument("--skip-heavy-checks", action="store_true")
    a = ap.parse_args(argv)
    try:
        lods = sorted({int(x) for x in a.lods.split(",") if x.strip() != ""})
    except ValueError:
        raise ParamError(f"--lods 형식: {a.lods}")
    if not lods or any(l not in (0, 1, 2) for l in lods):
        raise ParamError(f"--lods는 0,1,2 중에서: {a.lods}")
    try:
        seed = int(a.seed)
    except ValueError:
        raise ParamError(f"--seed는 정수: {a.seed}")
    if seed < 0 or seed > 2 ** 31 - 1:
        raise ParamError(f"--seed 범위 0 ~ 2^31−1: {seed}")
    clips = None if a.clips == "all" else [c for c in a.clips.split(",") if c]
    if clips is not None and not clips:
        raise ParamError("--clips가 비었다")
    return a, lods, clips, seed


REPO = os.path.normpath(os.path.join(HERE, "..", "..", ".."))
ASSETS_JSON = os.path.join(REPO, "Art", "ThirdParty", "MPFB2", "assets.json")
LICENSES_CSV = os.path.join(REPO, "Art", "LICENSES.csv")


class _Stages:
    """093 FR-09: 단계별 시간 로그 `[player] 단계 <이름> <초> s` (출력 파일에는 들어가지 않는다)."""

    def __init__(self):
        self.t0 = self.last = time.time()

    def mark(self, name):
        now = time.time()
        print(f"[player] 단계 {name} {now - self.last:.1f} s", flush=True)
        self.last = now


SKIPPED = {"ok": True, "skipped": True}


def generate(lods, clip_ids, seed, stem_dir, preview, command, skip_heavy=False):
    stage = _Stages()
    from player import bake, checks, export, preview as PV, rig, skeleton, textures, uv
    from player import body as B
    from player import face as F
    from player import hairstyles as H
    from player import headlod as HL
    from player import mpfb_src as MS

    blender = export.check_version()
    MS.require()
    R = B.reference()  # 056: MPFB2 기준 선수 + skeleton.configure — 클립 모듈보다 먼저
    stage.mark("reference")
    from player.clips import all_clips
    clips = all_clips()
    if clip_ids is not None:
        known = {c.id for c in clips}
        unknown = [c for c in clip_ids if c not in known]
        if unknown:
            raise ParamError(f"모르는 클립: {', '.join(unknown)}")
        clips = [c for c in clips if c.id in set(clip_ids)]
    stage.mark("clips")
    rig_obj, meshes, parts = rig.build(lods)
    stage.mark("rig")
    tags = bake.bake(rig_obj, clips)
    stage.mark("bake")
    tex = textures.write_all(os.path.join(stem_dir, "Textures"), seed, R)
    mm = {l: m for l, (o, m) in meshes.items()}
    pm = {k: m for k, (o, m) in parts.items()}
    if 0 in mm:  # 062 FR-20·31·91: 키트 구운 지도 (LOD0 키트 UV)
        from player import heightfield as HF
        tex.update(HF.write_kit(os.path.join(stem_dir, "Textures"), mm[0]))
    from player import suit as SU
    tex.update(SU.write_mask(os.path.join(stem_dir, "Textures")))  # 062 FR-27 정장 마스크
    stage.mark("textures")
    tree = B._ref_tree(R)
    face_json = F.face_json(R, tree)
    eye_keys = [{}] + [{f"Face_{a}_{sg}": r} for a, _, _, r in F.AXES if a.startswith(("eye", "brow")) for sg in ("pos", "neg")]
    lic, mpfb_files = checks.licenses(MS.used_files(), ASSETS_JSON, LICENSES_CSV)
    body_idx = R.groups["body"]
    summary = {
        "budgets": checks.budgets(mm, pm, tex),
        "extremes": checks.extremes(mm, pm, min(lods)),
        "clips": checks.clip_list(tags) if clip_ids is None else {"ok": True, "count": len(tags), "subset": True},
        "celebration": checks.celebration(tags) if clip_ids is None else {"ok": True, "subset": True},  # 060 FR-81·82
        "gaitSlide": checks.gait_slide(clips),
        "ground": checks.ground(clips),
        "reference": {"ok": abs(float(R.verts[body_idx, 1].max() - R.verts[body_idx, 1].min()) - 1.80) <= 0.005,
                      "heightM": float(R.verts[body_idx, 1].max() - R.verts[body_idx, 1].min())},
        "licenses": lic,
        "eyes": F.eyes_covered(R, tree, eye_keys),
        "teeth": F.teeth_covered(R, tree, F.distinct_key_sets()),   # 088 T30m: 개성 확장 축 극값에서 치아 노출 0
    }
    kb = {str(l): checks.kit_boundary(mm[l], l) for l in sorted(mm) if l < 2}
    summary["kitBoundary"] = dict(kb, ok=all(v["ok"] for v in kb.values()))
    summary["kitRimUv"] = checks.kit_rim_uv(mm[min(mm)])
    from player import skin as SK
    summary["skinDetail"] = checks.skin_detail(SK.LAST_METRICS)
    if 0 in mm:  # 062 AC-04: 재질 값 표·구운 디테일 (heightfield.FEAT·skin.FEAT는 텍스처를 쓸 때 채워진다)
        from player import heightfield as HF
        summary["material062"] = HF.material_summary(SK.LAST_METRICS, checks.SKIN_056_ROUGH)
        summary["bakedMaps"] = checks.baked_maps(HF.FEAT, SK.FEAT)
    summary["bodyShapes"] = checks.body_shapes(R, mm[min(mm)])  # 062 AC-01
    stage.mark("checks.basic")
    if 0 in mm:  # 062 T01: 시각 지표 (기준선·이후 비교, player/visual_metrics.py)
        from player import visual_metrics as VM
        summary["visual062"] = VM.all_metrics(mm, pm, os.path.join(stem_dir, "Textures"), H.STYLES)
        summary["outline"] = VM.outline_metrics(mm[0])  # 062 AC-02
        summary["hair062"] = VM.hair062(mm[0], {s: pm.get(f"{s}_LOD0") for s in H.STYLES},  # 062 AC-05·06
                                        VM.load_image(os.path.join(stem_dir, "Textures", "parts.png")), R)
        from player import hands as HD
        summary["hands"] = HD.hand_metrics(mm)
        summary["face062"] = checks.face062(R, mm, pm[HL.NAME], face_json, SK.LAST_METRICS)  # 062 AC-07·08
    stage.mark("checks.metrics")
    if 0 in mm:
        summary["proportions"] = checks.proportions(mm)
        summary["penetration"] = dict(SKIPPED) if skip_heavy else checks.penetration(clips, mm, pm, 0)
        stage.mark("checks.penetration")
        summary["kitMotion"] = dict(SKIPPED) if skip_heavy else checks.kit_motion(clips, mm, 0)  # 062 FR-21: 보조 뼈 상자 꼭짓점 관통 0
        stage.mark("checks.kitMotion")
        summary["kitCover"] = checks.kit_cover(mm)  # 062 T17a: 밑단 이동 ≤ 밑깔개 폭 (구멍 0)
        from player import headref as HR
        summary["headReference"] = HR.write(stem_dir, pm[HL.NAME], mm[0])  # 062 FR-67~69 (외형 팩 기준)
        suits = {l: pm[SU.NAME.format(l)] for l in lods if SU.NAME.format(l) in pm}
        summary["suit"] = dict(SKIPPED) if skip_heavy else SU.summary(clips, suits, pm)  # 062 FR-27·AC-15 (test_suit)
        stage.mark("checks.suit")
    from player import mhassets as MHA
    summary["mhFace"] = F.mh_face_summary(R)          # 088 AC-01
    if 0 in mm:                                         # 088 FR-53 (T28): 눈썹·속눈썹 메시
        brow_keys = eye_keys + [{k: 1.0} for k in sorted(R.extra_deltas) if k.startswith(B.EXPR_PREFIX)]
        summary["browLash"] = checks.brow_lash(R, pm, brow_keys)
    if 0 in mm:                                         # 088 AC-03: 시안 대비 충실도 (그루밍 굽기 스타일)
        from player.groom import bake as GB, fidelity as GF, styles as GS
        from player import visual_metrics as VM2
        parts_img = VM2.load_image(os.path.join(stem_dir, "Textures", "parts.png"))
        gf = {"styles": {}}
        for st in H.MESH_STYLES:
            if st not in GS.STYLES:
                gf["styles"][st] = {"approved": False, "ok": False, "iou": {}, "deltaE": None, "note": "그루밍 이식 전"}
                continue
            r0 = GB.shell_rect(GS.STYLES[st]["strand"])
            h_, w_ = parts_img.shape[:2]
            tile = parts_img[int(r0[1] * h_):int(r0[3] * h_), int(r0[0] * w_):int(r0[2] * w_), 0]   # Blender 픽셀 행 0 = 아래(v 0)
            import hashlib as _hl
            import inspect as _ins
            mr = float(tile.mean()) if tile.size else 0.5
            fk = _hl.sha256((GB._key(st, R) + _ins.getsource(GF) + _ins.getsource(GB) + f"{mr:.6f}" + str(sorted(lods))).encode()).hexdigest()[:16]
            fpath = os.path.join(GB.CACHE, f"fid-{st}-{fk}.json")   # 088 FR-16: 같은 입력이면 충실도 재계산 안 함
            if os.path.exists(fpath) and not os.environ.get("GROOM_NO_CACHE"):
                gf["styles"][st] = json.load(open(fpath, encoding="utf-8"))
            else:
                gf["styles"][st] = GF.evaluate(R, st, GB.summary(st, R), {l: pm[f"{st}_LOD{l}"] for l in lods if l < 2}, mr)
                json.dump(gf["styles"][st], open(fpath, "w", encoding="utf-8"))
        gf["ok"] = all(v["ok"] for v in gf["styles"].values())
        summary["groomFidelity"] = gf
        stage.mark("checks.groom")
    summary["mhLicenses"] = MHA.licenses()             # 088 AC-02
    legacy_mod = [f for f in ("player/hair.py", "player/hairtex.py", "groom_v2") if os.path.exists(os.path.join(HERE, f))]
    legacy_tex = [t for t in tex if t in ("skin.png", "skin_closeup.png", "skin_closeup_normal.png")]
    summary["noLegacy"] = {"ok": not legacy_mod and not legacy_tex, "modules": legacy_mod, "textures": legacy_tex,
                           "hairNotGroomed": [st for st in H.MESH_STYLES if st not in __import__("player.groom.styles", fromlist=["STYLES"]).STYLES]}
    summary["noLegacy"]["ok"] &= not summary["noLegacy"]["hairNotGroomed"]   # 088 AC-10
    export.write_glb(os.path.join(stem_dir, "player.glb"))
    export.strip_animation_channels(os.path.join(stem_dir, "player.glb"), skeleton.NAMES[MS.CORE_BONES:])  # 062: 손가락 채널 제거
    # 060 T24b (AC-14 클립 메모리): 세리머니 클립 키를 오차 한도 안에서 줄인다 — 정점·접촉·무릎 지지 프레임은 남긴다
    cel_keep = {}
    for t in tags:
        cel = t.get("celebration")
        if not cel:
            continue
        keep = set()
        if "apex" in cel:
            keep.add(int(cel["apex"]))
        if "touch" in cel:
            keep.add(int(cel["touch"]["frame"]))
        keep.update(int(k) for k in (cel.get("kneeSupport") or []))
        cel_keep[t["id"]] = keep
    # 091 (클립 메모리 080 예산 +80 % — GK 받기 동작 5개 추가): GK 클립도 같은 오차 한도로 키를 줄인다 — 접촉 프레임은 남긴다
    for t in tags:
        if t.get("group") == "keeper" and t["id"] not in cel_keep:
            c = t.get("contact")
            cel_keep[t["id"]] = {int(c["frame"])} if c else set()
    export.reduce_animation_keys(os.path.join(stem_dir, "player.glb"), cel_keep)
    from player import hands as HD
    export.write_json(os.path.join(stem_dir, "player.clips.json"),
                      {"schemaVersion": 1, "fps": 30, "clips": tags, "handPoses": HD.clips_json()})  # 062 FR-11
    export.write_json(os.path.join(stem_dir, "player.face.json"), face_json)
    # 055 FR-70·71: 형태 지표(클립 → 지표)와 연구 기준 스틱 피겨
    from player import gait_metrics as GM
    from player.clips import reference as REF
    gm = {"schemaVersion": 1, "spec": "specs/055-running-form FR-70", "clips": {}, "kicks": {}}
    for c in clips:
        if c.group == "locomotion" and c.loop and c.tags.get("gait") not in (None, "idle"):
            gm["clips"][c.id] = GM.round_floats(GM.locomotion(c))
        elif c.tags.get("football") in ("start", "stop"):
            gm["clips"][c.id] = GM.round_floats(GM.football(c))
        elif c.tags.get("contact") and c.tags["contact"]["part"] in ("RightFoot", "LeftFoot") and c.tags.get("kind"):
            gm["kicks"][c.id] = GM.round_floats(GM.kick(c))
    export.write_json(os.path.join(stem_dir, "player.gait-metrics.json"), gm)
    export.write_json(os.path.join(stem_dir, "player.gait-reference.json"), REF.build())
    layout = {
        "schemaVersion": 3,
        "generator": {"blender": blender, "script": "gen_player.py", "command": command, "seed": seed,
                      "mpfb": {"version": MS.version(), "files": mpfb_files},
                      "makehuman": {"files": __import__("player.mhassets", fromlist=["used_files"]).used_files()}},   # 088 FR-05
        "skeleton": {"refHeight": skeleton.REF_HEIGHT, "heightRangeCm": list(checks.HEIGHT_RANGE_CM),
                     "bones": [{"name": n, "parent": p, "head": list(h), "tail": list(t)} for n, p, h, t in skeleton.BONES]},
        "uv": uv.layout(),
        "shapes": sorted({k for (o, m) in list(meshes.values()) for k in m.deltas}),
        "hair": {st: [f"{st}_LOD{l}" for l in lods] for st in H.MESH_STYLES},
        "hairStyles": [dict({"name": st, "family": H.FAMILY[st],
                             "meshes": [f"{st}_LOD{l}" for l in lods] if st in H.MESH_STYLES else None}, **H.layout_info(st))
                       for st in H.STYLES],  # 062: group·strand·hairline·colorPoint (필드 추가만)
        "headCloseup": HL.NAME,
        "handPoses": __import__("player.hands", fromlist=["layout_json"]).layout_json(),  # 062 FR-11 (Unity HandPose)
        "kitBones": skeleton.kit_layout(),  # 062 FR-21 (Unity KitSecondaryMotion: 축·이동 상자)
        "outfits": {"suit": {"meshes": [SU.NAME.format(l) for l in lods], "mask": "Textures/" + SU.MASK}},  # 062 FR-27
        "materials": list(rig.MATERIALS),
        "textures": {k: list(v) for k, v in sorted(tex.items())},
        "summary": summary,
    }
    export.write_json(os.path.join(stem_dir, "player.layout.json"), layout)
    stage.mark("export")
    print(f"[player] 미리보기 제외 {time.time() - stage.t0:.1f} s", flush=True)
    if preview:
        objs = {l: o for l, (o, m) in meshes.items()}
        PV.lineup(rig_obj, objs, os.path.join(stem_dir, "player.preview-lineup.png"), stem_dir)
        hair_objs = {st: parts[f"{st}_LOD{min(objs)}"][0] for st in H.MESH_STYLES}
        PV.heads(rig_obj, objs[min(objs)], hair_objs, os.path.join(stem_dir, "player.preview-heads.png"), stem_dir)
        PV.base_heads(R, os.path.join(stem_dir, "player.preview-base-heads.png"), stem_dir)  # 062 T25 바탕 머리 8개 시안
        ids = [i for i in PV.POSE_IDS if i in {t["id"] for t in tags}]
        if ids:
            PV.poses(rig_obj, objs[min(objs)], tags, ids, os.path.join(stem_dir, "player.preview-poses.png"), stem_dir)
        keeper = [i for i in PV.KEEPER_POSE_IDS if i in {t["id"] for t in tags}]
        if keeper:
            PV.poses(rig_obj, objs[min(objs)], tags, keeper, os.path.join(stem_dir, "player.preview-keeper.png"), stem_dir)
        film = [i for i in PV.FILM_IDS if i in {t["id"] for t in tags}]
        if film:
            PV.filmstrip(rig_obj, objs[min(objs)], tags, film, os.path.join(stem_dir, "player.preview-film.png"), stem_dir)
    if preview:
        stage.mark("preview")
    failed = [k for k, v in summary.items() if not v.get("ok")]
    tris = {l: summary["budgets"]["lods"][str(l)]["triangles"] for l in lods}
    print(f"[player] triangles {tris}, clips {len(tags)}, textures {len(tex)}, parts {len(parts)}")
    return failed, summary


def main(argv):
    try:
        a, lods, clip_ids, seed = parse(argv)
    except ParamError as e:
        print(f"[player] 인자 오류: {e}", file=sys.stderr)
        return 2
    out = os.path.abspath(a.out)
    tmp = tempfile.mkdtemp(prefix="gen_player-")
    t0 = time.time()
    # 출력 경로는 기록하지 않는다 (같은 인자 → 같은 바이트)
    rest, skip = [], False
    for x in argv:
        if skip:
            skip = False
            continue
        if x == "--out":
            skip = True
            continue
        rest.append(x)
    command = " ".join(["gen_player.py", "--out", "<out>"] + rest)
    try:
        sys.path.insert(0, HERE)
        from player import mpfb_src as MS
        try:
            failed, summary = generate(lods, clip_ids, seed, tmp, not a.no_preview, command, a.skip_heavy_checks)
        except MS.MpfbMissing as e:
            print(f"[player] MPFB2 없음: {e}", file=sys.stderr)
            return 4
        if failed:
            import json
            print(f"[player] 검사 실패: {failed}", file=sys.stderr)
            for k in failed:
                print(json.dumps(summary[k], ensure_ascii=False, default=str)[:2000], file=sys.stderr)
            if os.environ.get("PLAYER_FAIL_DUMP"):   # 진단: 실패 요약 전체를 파일로 (088)
                with open(os.environ["PLAYER_FAIL_DUMP"], "w", encoding="utf-8") as fd:
                    json.dump(summary, fd, ensure_ascii=False, default=str)
            return 3
        os.makedirs(out, exist_ok=True)
        for root, _, files in os.walk(tmp):
            for f in sorted(files):
                src = os.path.join(root, f)
                dst = os.path.join(out, os.path.relpath(src, tmp))
                os.makedirs(os.path.dirname(dst), exist_ok=True)
                shutil.copyfile(src, dst)
        print(f"[player] 완료 {time.time() - t0:.1f} s → {out}")
        return 0
    except ParamError as e:
        print(f"[player] 인자 오류: {e}", file=sys.stderr)
        return 2
    finally:
        shutil.rmtree(tmp, ignore_errors=True)


if __name__ == "__main__":
    code = main(sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else [])
    sys.stdout.flush()
    sys.stderr.flush()
    os._exit(code)
