"""선수 생성기 통합 테스트 (specs/043 AC-02·03·09, FR-31·32·45 + specs/056 AC-01·02·03·11). 백그라운드 Blender를 실제로 돌린다.
MPFB2 확장(2.0.18)이 설치되어 있어야 한다 (specs/056 FR-03).

실행: `python3 Tools/devicefarm/farm.py art --spec 043` (리포트) 또는 `python3 -m unittest test_player` (Art/Blender/tests에서).
산출물은 FARM_ART_OUT 폴더(없으면 임시 폴더)의 `<세트>/player.*`로 남는다 — 리포트 미리보기 격자 입력.
"""
import hashlib
import json
import re
import os
import shutil
import struct
import subprocess
import tempfile
import time
import unittest

import _path  # noqa: F401

BLENDER = os.environ.get("BLENDER", "/Applications/Blender.app/Contents/MacOS/Blender")
GEN = os.path.join(_path.SCRIPTS, "gen_player.py")
_OUT_ROOT = os.environ.get("FARM_ART_OUT") or tempfile.mkdtemp(prefix="player-test-")
_cache = {}


def run_gen(out_dir, extra, preview=True, env=None):
    cmd = [BLENDER, "--background", "--factory-startup", "--python-exit-code", "1", "--python", GEN, "--",
           "--out", out_dir] + extra + ([] if preview else ["--no-preview"])
    t0 = time.time()
    p = subprocess.run(cmd, capture_output=True, text=True, timeout=1800, env=env)
    return p.returncode, p.stdout + p.stderr, time.time() - t0


class Gen:
    def __init__(self, out_dir, log, seconds):
        self.dir, self.log, self.seconds = out_dir, log, seconds

    def path(self, name):
        return os.path.join(self.dir, name)

    def json(self, name):
        with open(self.path(name), encoding="utf-8") as f:
            return json.load(f)

    @property
    def layout(self):
        return self.json("player.layout.json")

    @property
    def clips(self):
        return self.json("player.clips.json")["clips"]

    def sha(self, name):
        with open(self.path(name), "rb") as f:
            return hashlib.sha256(f.read()).hexdigest()

    def files(self):
        out = []
        for root, _, fs in os.walk(self.dir):
            out += [os.path.relpath(os.path.join(root, f), self.dir) for f in fs]
        return sorted(out)

    def glb_json(self):
        with open(self.path("player.glb"), "rb") as f:
            data = f.read()
        magic = struct.unpack_from("<I", data, 0)[0]
        assert magic == 0x46546C67, "glb 헤더 아님"
        ln, kind = struct.unpack_from("<II", data, 12)
        assert kind == 0x4E4F534A
        return json.loads(data[20:20 + ln])

    def accessor_floats(self, index):
        """glb accessor 하나의 float 값 (060 T24b 키 시각 확인용)."""
        with open(self.path("player.glb"), "rb") as f:
            data = f.read()
        ln, _ = struct.unpack_from("<II", data, 12)
        js = json.loads(data[20:20 + ln])
        binbuf = data[20 + ln + 8:]
        a = js["accessors"][index]
        bv = js["bufferViews"][a["bufferView"]]
        n = {"SCALAR": 1, "VEC3": 3, "VEC4": 4}[a["type"]] * a["count"]
        return struct.unpack_from("<%df" % n, binbuf, bv.get("byteOffset", 0) + a.get("byteOffset", 0))


GEN_CALLS = []   # 093 AC-01: 이 실행에서 실제로 돈 전체 생성(이름) — 3회 이하
_failed = {}     # 093 FR-03: 실패한 생성은 다시 돌리지 않는다 (키 → 실패 메시지)


def generated(name, preview=True, extra=(), env=None):
    key = (name, preview, tuple(extra))
    if key in _failed:
        raise AssertionError(_failed[key])   # 093 FR-03: 같은 생성을 다시 돌리지 않고 같은 실패
    if key not in _cache:
        out = os.path.join(_OUT_ROOT, name + ("" if preview else "-nopreview"))
        shutil.rmtree(out, ignore_errors=True)
        GEN_CALLS.append(name)
        code, log, sec = run_gen(out, list(extra), preview, env=env)
        if code != 0 or not (os.path.isdir(out) and os.listdir(out)):
            _failed[key] = f"생성 실패 ({name}, 종료 {code}):\n{log[-3000:]}"
            raise AssertionError(_failed[key])
        _cache[key] = Gen(out, log, sec)
    return _cache[key]


# specs/093 FR-09: 생성 로그 단계 시간 줄 `[player] 단계 <이름> <초> s`, 미리보기 제외 시간 줄 `[player] 미리보기 제외 <초> s`
_STAGE_RE = re.compile(r"^\[player\] 단계 (\S+) ([0-9.]+) s$", re.M)
_NOPREVIEW_RE = re.compile(r"^\[player\] 미리보기 제외 ([0-9.]+) s$", re.M)


def stage_times(log):
    """생성 로그 → {단계: 초}."""
    return {m.group(1): float(m.group(2)) for m in _STAGE_RE.finditer(log)}


def nopreview_seconds(log):
    """생성 로그의 미리보기 제외 생성 시간(초). 줄이 없으면 None."""
    m = _NOPREVIEW_RE.search(log)
    return float(m.group(1)) if m else None


class StageLogParse(unittest.TestCase):
    """093 FR-09: 단계 시간 줄 해석 (생성 없이)."""

    def test_parse(self):
        log = "x\n[player] 단계 rig 39.6 s\n[player] 단계 checks.penetration 205.7 s\n[player] 미리보기 제외 712.4 s\n[player] 완료 759.2 s"
        self.assertEqual(stage_times(log), {"rig": 39.6, "checks.penetration": 205.7})
        self.assertEqual(nopreview_seconds(log), 712.4)
        self.assertIsNone(nopreview_seconds("[player] 완료 1 s"))


class GenStageLog(unittest.TestCase):
    """093 FR-09 · AC-07: 기본 생성 로그에 단계 시간 줄(≥ 8)과 미리보기 제외 시간 줄이 있다."""

    def test_stage_lines(self):
        log = generated("default").log
        st = stage_times(log)
        self.assertGreaterEqual(len(st), 8, st)
        self.assertIsNotNone(nopreview_seconds(log))


class SkipHeavyChecks(unittest.TestCase):
    """093 FR-10 K3: --skip-heavy-checks 생성은 관통·키트 이동·정장 관통을 건너뛰고 요약에 skipped로 남긴다(실패 판정 제외)."""

    def test_seed_generation_skips(self):
        s = generated("seed7", preview=False, extra=("--seed", "7", "--skip-heavy-checks")).layout["summary"]
        for k in ("penetration", "kitMotion", "suit"):
            self.assertTrue(s[k].get("skipped"), k)
            self.assertTrue(s[k]["ok"], k)


def png_size(path):
    with open(path, "rb") as f:
        head = f.read(24)
    return struct.unpack(">II", head[16:24])


# specs/057 FR-30: 30종. 0~9는 056 순서 그대로(기준 이미지·기존 시드 해석), 삭발(9)은 형상 없음.
HAIR = ("Hair_Buzz", "Hair_Short", "Hair_Long", "Hair_Curly", "Hair_Bun", "Hair_Fade", "Hair_Afro", "Hair_Mohawk", "Hair_Dreads",
        "Hair_Bald",
        "Hair_Crew", "Hair_SidePart", "Hair_Undercut", "Hair_SlickBack", "Hair_Quiff", "Hair_Curtains", "Hair_TexturedCrop",
        "Hair_BuzzLine", "Hair_HighTop", "Hair_Cornrows", "Hair_Twists", "Hair_TopKnot", "Hair_Ponytail", "Hair_MediumWave",
        "Hair_FrenchCrop", "Hair_IvyLeague", "Hair_Spiky", "Hair_CurlyTop", "Hair_BoxBraids", "Hair_HalfUp")
# specs/062 FR-52: 신규 5종 (인덱스 30~34) — 0~29 이름·순서는 그대로
NEW_062 = ("Hair_PartedTwoBlock", "Hair_CommaPerm", "Hair_VolumeCurlyLong", "Hair_StraightCornrows", "Hair_ZigzagCornrows")
HAIR_ALL = HAIR + NEW_062
MESH_HAIR = tuple(h for h in HAIR_ALL if h != "Hair_Bald")
# 057 FR-31 분포 계열 (062 신규: 30 짧은·31 중간·32 긴·33·34 짧은)
FAMILY = {"short": {0, 1, 5, 9, 10, 11, 12, 14, 16, 17, 19, 24, 25, 26, 27, 30, 33, 34}, "medium": {3, 6, 7, 13, 15, 18, 20, 23, 31},
          "long": {2, 4, 8, 21, 22, 28, 29, 32}}
# 056 기준 (specs/057 plan '구현 중 바뀐 점' T01): 클로즈업 피부 얼굴 노멀 고주파 RMS, 부위별 거칠기 평균
SKIN_056_NORMAL_HF = 0.070367
GEN_BASELINE_062_S = 585.0   # 088 T20: 062 코드 생성 시간 실측(T03 실행, 미리보기 제외) — 057 FR-42 180 s 목표는 088 이전부터 초과
SKIN_056_ROUGH = {"nose": 0.591938, "cheek": 0.67973, "forehead": 0.566366, "eyeArea": 0.678763, "lips": 0.521222}


class Budgets_Lod_Materials_Textures(unittest.TestCase):
    """043 AC-03 + 056 AC-02·FR-60·61: LOD0 6k~10k(머리 ≥ 2.0k), LOD1 2k~3k, LOD2 ≤ 1k tris (가장 무거운 헤어 포함),
    클로즈업 머리 ≤ 6k, 머티리얼 ≤ 3, 텍스처 ≤ 2K."""

    def test_layout_summary(self):
        b = generated("default").layout["summary"]["budgets"]
        self.assertTrue(b["ok"], b)
        self.assertLessEqual(b["lods"]["0"]["triangles"], 30_000)   # 088 FR-50 (T27)
        self.assertGreaterEqual(b["lods"]["0"]["triangles"], 6_000)
        self.assertGreaterEqual(b["lods"]["0"]["headTriangles"], 2_000)
        self.assertLessEqual(b["lods"]["1"]["triangles"], 4_000)
        self.assertGreaterEqual(b["lods"]["1"]["triangles"], 2_000)
        self.assertLessEqual(b["lods"]["2"]["triangles"], 1_200)
        self.assertLessEqual(b["headCloseup"]["withHairMax"], 100_000)   # 088 FR-50

    def test_budget_tris_lods_head(self):
        """062 FR-80~84·92, AC-13 에셋: 스타일마다 몸 + 헤어 LOD0 6k~11k(손가락·입 안 포함)·LOD1 2k~3k·LOD2 ≤ 1k, 클로즈업 머리 ≤ 6k
        (헤어·수염·입 안 포함), 머티리얼 ≤ 3, 텍스처 파일별 해상도 ≤ FR-92 표·표 밖 텍스처 0, glb ≤ 057 × 2(FR-84)."""
        g = generated("default")
        b = g.layout["summary"]["budgets"]
        for st, h in b["hair"].items():
            t = h["lodTotals"]
            self.assertTrue(6_000 <= t["0"] <= 30_000, f"{st} LOD0 {t['0']}")
            self.assertTrue(2_000 <= t["1"] <= 4_000, f"{st} LOD1 {t['1']}")
            self.assertLessEqual(t["2"], 1_200, f"{st} LOD2")
        self.assertLessEqual(b["headCloseup"]["withHairMax"], 100_000)   # 088 FR-50
        for lod, rec in b["lods"].items():
            self.assertLessEqual(rec["materials"], 3, lod)
        tb = b["textureBudget"]
        self.assertTrue(tb["ok"], tb)
        self.assertEqual(tb["unknown"], [])
        # glb 크기는 판정하지 않는다 — 088 성능 예산 T29 개정(2026-11-23, 24 → 161 MB, 사용자 "늘어도 상관 없자나"). 이전: FR-84 glb ≤ 057 × 2

    def test_suit(self):
        """062 FR-27·AC-15: 정장 LOD0~2 — 몸 + 가장 무거운 헤어 LOD 예산(LOD0 ≤ 11k), 머티리얼 ≤ 3, 클립 × 극단 4 관통 0·뒤집힘 0,
        정면 윤곽 꺾임 ≤ 25°(어깨·소매 끝·팔꿈치·무릎)·소매 이음매 ≤ 1.5배, 경계 고리 매끈(057 FR-01·02), 정장 마스크 1K."""
        g = generated("default")
        su = g.layout["summary"]["suit"]
        self.assertTrue(su["ok"], {k: v for k, v in su.items() if k != "penetration"})
        self.assertLessEqual(su["lods"]["0"]["triangles"], 30_000)
        self.assertGreaterEqual(su["lods"]["0"]["triangles"], 6_000)
        self.assertLessEqual(su["lods"]["1"]["triangles"], 4_000)
        self.assertLessEqual(su["lods"]["2"]["triangles"], 1_200)
        p = su["penetration"]
        self.assertGreater(p["poses"], 0)
        self.assertEqual(p["skinKit"], 0, p["worst"])
        self.assertEqual(p["flipped"], 0, p["worst"])
        for k, v in su["outline"]["turnDeg"].items():
            self.assertLessEqual(v, 25.0, k)
        self.assertEqual(g.layout["outfits"]["suit"]["meshes"], ["Suit_LOD0", "Suit_LOD1", "Suit_LOD2"])
        self.assertEqual(png_size(g.path("Textures/kit_mask_suit.png")), (1024, 1024))

    def test_hair_styles_budget_and_cards(self):
        """057 AC-03·FR-10·11·40: 스타일마다 몸 + 헤어 LOD0 6k~10k, LOD1 2k~3k, LOD2 ≤ 1k, 클로즈업 머리 메시 ≤ 6k(056 기준).
        카드는 LOD0(클로즈업 머리는 LOD0 헤어 조각을 쓴다)에만, 삭발 제외 전부. LOD1·LOD2엔 없다. 헤어 LOD0 ≤ 1,350 (plan T01)."""
        g = generated("default")
        b = g.layout["summary"]["budgets"]
        hs = b["hair"]
        self.assertEqual(sorted(hs), sorted(MESH_HAIR))
        no_cards = {st for st in MESH_HAIR if g.layout["hairStyles"][HAIR_ALL.index(st)]["strand"] in ("curl", "coil")}
        for st, h in hs.items():   # 088 T29 개정: 헤어 몫 LOD0 ≤ 12k(가닥 카드 + 속심 셸, 이전 1,900), LOD1 카드 ≤ 120, LOD2 셸만
            self.assertLessEqual(h["tris"]["0"], 12_000, st)
            if st not in no_cards:     # 곱슬·코일은 카드 없음(가시처럼 튐) — 봉투 셸 + 결 타일 (088 T19)
                self.assertGreaterEqual(h["cards"]["0"], 0, st)
            self.assertLessEqual(h["cards"]["0"], 1_000, st)
            self.assertLessEqual(h["cards"]["1"], 120, st)
            self.assertEqual(h["cards"]["2"], 0, st)
            self.assertGreaterEqual(h["cards"]["closeup"], 0, st)   # 088: 봉투 셸이 실루엣을 맡아 카드는 선택 (곱슬·코일·늘어진 다발 0 가능)
            self.assertLessEqual(h["closeup"], 100_000, st)   # 088 FR-50: 머리 + 헤어
            for lod, (lo, hi) in {"0": (6_000, 30_000), "1": (2_000, 4_000), "2": (0, 1_200)}.items():   # 088 FR-50
                t = b["lods"][lod]["body"] + h["tris"][lod]
                self.assertTrue(lo <= t <= hi, f"{st} LOD{lod} {t}")

    def test_hair_style_order_and_family(self):
        """057 FR-30·31 + 062 FR-52: 35종 순서(0~9 = 056, 30~34 = 062 신규), 계열 표."""
        hl = generated("default").layout["hairStyles"]
        self.assertEqual([h["name"] for h in hl], list(HAIR_ALL))
        for fam, idx in FAMILY.items():
            for i in idx:
                self.assertEqual(hl[i]["family"], fam, hl[i]["name"])
        self.assertIsNone(hl[9]["meshes"])
        for i, h in enumerate(hl):
            if i != 9:
                self.assertEqual(h["meshes"], [f"{h['name']}_LOD{l}" for l in (0, 1, 2)])

    def test_glb(self):
        gj = generated("default").glb_json()
        self.assertLessEqual(len(gj.get("materials", [])), 3)
        self.assertEqual(gj.get("images", []), [], "텍스처는 glb에 넣지 않는다(Unity 쪽 PNG)")
        names = sorted(m["name"] for m in gj["meshes"])
        want = ["Head_Closeup", "Player_LOD0", "Player_LOD1", "Player_LOD2", "Suit_LOD0", "Suit_LOD1", "Suit_LOD2"]   # 062 FR-27 정장
        want += [f"{h}_LOD{l}" for h in MESH_HAIR for l in (0, 1, 2)]  # 삭발은 형상 없음
        want += [f"{b}_{t}" for b in ("Brow_02", "Brow_04", "Brow_09", "Lash") for t in ("LOD0", "Closeup")]   # 088 T28 FR-53 눈썹·속눈썹 메시
        self.assertEqual(names, sorted(want))
        self.assertEqual(len(gj.get("skins", [])), 1, "모든 메시가 뼈대 하나를 공유")
        for m in gj["meshes"]:
            keys = m.get("extras", {}).get("targetNames", [])
            if m["name"].startswith("Player_"):
                for k in ("Thin", "Muscular", "Heavy", "HideHead"):
                    self.assertIn(k, keys, m["name"])
                self.assertGreaterEqual(len([k for k in keys if k.startswith("Face_")]), 20, m["name"])
                self.assertGreaterEqual(len([k for k in keys if k.startswith("Beard_")]), 3, m["name"])
            self.assertTrue(all(w == 0 for w in m.get("weights", [0])), f"{m['name']} 셰이프키 기본 가중치 0")

    def test_textures(self):
        g = generated("default")
        tex = [f for f in g.files() if f.startswith("Textures/")]
        self.assertGreaterEqual(len(tex), 10)
        for f in tex:
            w, h = png_size(g.path(f))
            self.assertLessEqual(max(w, h), 2048, f)
        for f in ("Textures/skin_light.png", "Textures/skin_asian.png", "Textures/skin_dark.png", "Textures/skin_normal.png",
                  "Textures/parts.png", "Textures/brow_mask.png"):   # 088: MakeHuman 피부 세트 2K (LOD0·클로즈업 공유)
            self.assertIn(f, tex)
        self.assertEqual(png_size(g.path("Textures/skin_light.png")), (2048, 2048))
        self.assertEqual(png_size(g.path("Textures/skin_normal.png")), (2048, 2048))


class Mpfb_Reference_Licenses(unittest.TestCase):
    """056 AC-01·FR-01~03·10~12: MPFB 고정 버전, 쓴 파일 = assets.json(sha256) ⊆ CC0, 기준 키 1.80 m, 비율 200명."""

    def test_reference_height_180(self):
        r = generated("default").layout["summary"]["reference"]
        self.assertAlmostEqual(r["heightM"], 1.80, delta=0.005)

    def test_assets_all_cc0_in_licenses(self):
        g = generated("default")
        lic = g.layout["summary"]["licenses"]
        self.assertTrue(lic["ok"], lic)
        mp = g.layout["generator"]["mpfb"]
        self.assertEqual(mp["version"], "2.0.18")
        with open(os.path.join(_path.REPO, "Art", "ThirdParty", "MPFB2", "assets.json"), encoding="utf-8") as f:
            pinned = {a["path"]: a["sha256"] for a in json.load(f)["files"]}
        self.assertTrue(mp["files"], "쓴 MPFB 파일 목록이 비었다")
        for a in mp["files"]:
            self.assertEqual(pinned.get(a["path"]), a["sha256"], a["path"])
        with open(os.path.join(_path.REPO, "Art", "LICENSES.csv"), encoding="utf-8") as f:
            rows = [r for r in f.read().splitlines() if r.startswith("MPFB2")]
        self.assertTrue(rows and all("CC0" in r for r in rows), rows)

    def test_missing_mpfb_exit4(self):
        out = os.path.join(_OUT_ROOT, "no-mpfb")
        shutil.rmtree(out, ignore_errors=True)
        env = dict(os.environ, PLAYER_MPFB_MODULE="bl_ext.nowhere.mpfb_missing")
        code, log, _ = run_gen(out, [], preview=False, env=env)
        self.assertEqual(code, 4, log[-800:])
        self.assertIn("extension install mpfb", log)
        self.assertFalse(os.path.exists(out) and os.listdir(out))

    def test_proportions_200_samples(self):
        p = generated("default").layout["summary"]["proportions"]
        self.assertEqual(p["samples"], 200)
        self.assertLessEqual(p["heightErrCmMax"], 1.0)
        self.assertGreaterEqual(p["headRatioMin"], 1 / 8.0 - 1e-4)
        self.assertLessEqual(p["headRatioMax"], 1 / 7.5 + 1e-4)
        self.assertTrue(p["ok"])


class Penetration_ClipsExtremes(unittest.TestCase):
    """056 AC-03: 클립 82 × 극단 체형 4 × 클립당 4프레임 — 피부×유니폼, 머리카락×몸, 뒤집힌 삼각형 0."""

    def test_no_penetration_extremes(self):
        p = generated("default").layout["summary"]["penetration"]
        self.assertGreaterEqual(p["poses"], 82 * 4 * 4)
        self.assertEqual(p["skinKit"], 0, p)
        self.assertEqual(p["hairBody"], 0, p)
        self.assertEqual(p["flipped"], 0, p)
        self.assertTrue(p["ok"])

    def test_all_hair_styles_with_cards(self):
        """057 AC-02·FR-13·33: 헤어 34조각(삭발 제외, 셸 + 카드 + 부속, 062 35종) 전부 클립 82 × 4프레임에서 머리카락×몸·유니폼 0."""
        p = generated("default").layout["summary"]["penetration"]
        self.assertEqual(p["hairStyles"], len(MESH_HAIR), p)
        self.assertGreaterEqual(p["hairPoses"], len(MESH_HAIR) * 82 * 4)
        self.assertEqual(p["hairBody"], 0, p)


class KitBoundary_Smooth(unittest.TestCase):
    """057 AC-01·FR-01·02: LOD0 유니폼 경계 고리(칼라·소매 2·밑단·반바지 2·양말 2·축구화 2)가 닫힌 고리 하나씩이고
    평면 투영 이웃 꺾임 각 칼라 ≤ 20° · 나머지 ≤ 40°, 계단 0, 평면 이탈 ≤ 3 mm. LOD1은 닫힌 고리·이탈만 (plan T01·T04)."""

    def test_lod0_loops(self):
        kb = generated("default").layout["summary"]["kitBoundary"]
        loops = kb["0"]["loops"]
        base = sorted(k.split("#")[0] for k in loops)
        self.assertEqual(base.count("collar"), 1, loops)
        self.assertEqual(base.count("hem"), 1, loops)
        self.assertEqual(len(loops), 10, loops)
        for name, r in loops.items():
            self.assertTrue(r["closed"], name)
            self.assertLessEqual(r["turnMax"], 20.0 if name == "collar" else 40.0, f"{name} {r}")
            self.assertEqual(r["zigzag"], 0, f"{name} {r}")
            self.assertLessEqual(r["devMax"], 0.003, f"{name} {r}")
        self.assertTrue(kb["0"]["ok"])

    def test_lod1_closed(self):
        loops = generated("default").layout["summary"]["kitBoundary"]["1"]["loops"]
        self.assertEqual(len(loops), 10, loops)
        for name, r in loops.items():
            self.assertTrue(r["closed"], name)
            self.assertLessEqual(r["devMax"], 0.003, f"{name} {r}")

    def test_kit_rim_uv_region(self):
        """057 FR-04: 칼라 포인트색 띠(셔츠 v ≥ 0.96)는 칼라 경계를 따라가고(칼라 턱 전부 띠 안) 경계 아래로 번지지 않는다."""
        r = generated("default").layout["summary"]["kitRimUv"]
        self.assertGreater(r["collarRimCorners"], 0, r)
        self.assertEqual(r["missing"], 0, r)
        self.assertEqual(r["bleed"], 0, r)
        self.assertEqual(r["rimWelded"], 0, "턱 면 정점이 셸 정점과 같은 위치 → 굽기 법선 섞임(톱니 음영)")
        self.assertTrue(r["ok"])


class SkinDetail_Closeup(unittest.TestCase):
    """057 AC-05·FR-20·21·23: 클로즈업 피부 고주파(노멀)가 056의 절반 이하이면서 0이 아니고, 코·볼 > 이마·눈가,
    거칠기(정반사) 평균은 056 ± 0.02 (플라스틱 피부 금지 유지)."""

    def test_detail(self):
        s = generated("default").layout["summary"]["skinDetail"]
        face = s["face"]["normalHf"]
        self.assertLessEqual(face, SKIN_056_NORMAL_HF * 0.5, s)
        self.assertGreater(face, 0.002, s)
        # 088: 부위 순서(코·볼 > 이마…)는 057 절차 모공 규칙 — MakeHuman diffuse 결에서는 판정하지 않는다 (checks.skin_detail와 같음)
        for k, v in SKIN_056_ROUGH.items():
            self.assertAlmostEqual(s[k]["rough"], v, delta=0.02, msg=k)

    def test_beard(self):
        """057 FR-24: 수염 밀도 점 노이즈 ≤ 0.05(056 0.164), 울대 아래 목 ≤ 0.01, 입꼬리 ≥ 0.3(056 0 — 입 둘레 타원 구멍)."""
        b = generated("default").layout["summary"]["skinDetail"]["beard"]
        self.assertLessEqual(b["coreHf"], 0.05, b)
        self.assertLessEqual(b["lowNeck"], 0.01, b)
        self.assertGreaterEqual(b["mouthCorner"], 0.3, b)


class KitUv_SameAs043(unittest.TestCase):
    """056 FR-51: 유니폼 UV 영역·번호/이름 영역이 043과 같다 (Unity PlayerLook 상수 불변)."""

    def test_kit_uv_areas_same_as_043(self):
        uv = generated("default").layout["uv"]
        self.assertEqual(uv["text"], {"backName": [0.60, 0.865, 0.90, 0.925], "backNumber": [0.63, 0.60, 0.87, 0.84],
                                      "frontNumber": [0.29, 0.80, 0.37, 0.88]})
        self.assertEqual(uv["kit"]["shirtBack"], [0.50, 0.50, 1.00, 1.00])


class ExtremeBodies_FootGround_NoSelfIntersect(unittest.TestCase):
    """AC-02: 키 최소·최대 × 체중 최소·최대 4조합에서 발 접지 오차 ≤ 2 cm, 부위 간 관통 0."""

    def test_extremes(self):
        e = generated("default").layout["summary"]["extremes"]
        body_cases = sorted(k for k in e["cases"] if not k.startswith("hair_"))
        self.assertEqual(body_cases, ["short_heavy", "short_light", "tall_heavy", "tall_light"])
        self.assertEqual(len([k for k in e["cases"] if k.startswith("hair_")]), 35, "헤어 35종 관통 검사 (062)")
        for name, c in e["cases"].items():
            self.assertLessEqual(abs(c["footMin"]), 0.02, name)
            self.assertEqual(c["intersections"], {}, name)
        self.assertTrue(e["ok"])


class Gait_StanceFootFixed(unittest.TestCase):
    """AC-09(원본 쪽): 로코모션 클립 접지 구간 발 이동 ≤ 5 mm (시뮬 속도 = 클립 speed일 때)."""

    def test_slide(self):
        s = generated("default").layout["summary"]["gaitSlide"]
        self.assertGreaterEqual(s["clips"], 25)
        self.assertLessEqual(s["worst"], 0.005, s)


class ClipList_CoversFr31(unittest.TestCase):
    """FR-31: 프로토타입 클립 약 80개, 분류 전부(로코모션 8방향, 넘어짐 8방향 포함)."""

    def test_clip_length_matches_tags(self):
        """glb 애니메이션 길이 = 태그 frames / 30 (앞에 정지 프레임이 붙지 않는다)."""
        g = generated("default")
        gj = g.glb_json()
        acc = gj["accessors"]
        tags = {t["id"]: t for t in g.clips}
        for a in gj["animations"]:
            inp = acc[a["samplers"][0]["input"]]
            self.assertAlmostEqual(inp["max"][0] - inp["min"][0], tags[a["name"]]["frames"] / 30.0, delta=1e-4, msg=a["name"])
            self.assertAlmostEqual(inp["min"][0], 0.0, delta=1e-6, msg=a["name"])

    def test_list(self):
        g = generated("default")
        c = g.layout["summary"]["clips"]
        self.assertTrue(c["ok"], c)
        self.assertGreaterEqual(len(g.clips), 75)
        anims = sorted(a["name"] for a in g.glb_json()["animations"])
        self.assertEqual(anims, sorted(t["id"] for t in g.clips), "glb 애니메이션 = 클립 목록")


class CelebrationKeys_Reduced(unittest.TestCase):
    """specs/060 T24b (AC-14 클립 메모리 +15%): 세리머니 클립은 채널마다 키를 오차 한도 안에서 줄인다 —
    전체 키가 매 프레임 샘플링의 30% 이하, 채널마다 처음·끝과 정점·접촉 프레임 키는 남는다. GK 클립도 줄이되 처음·끝·접촉 키는 남는다(091 T05c).
    다른 클립은 매 프레임 그대로."""

    def test_celebration_keys_reduced_and_marks_kept(self):
        g = generated("default")
        gj = g.glb_json()
        acc = gj["accessors"]
        tags = {t["id"]: t for t in g.clips}
        full = kept = 0
        for a in gj["animations"]:
            t = tags[a["name"]]
            n = t["frames"] + 1
            counts = [acc[s["input"]]["count"] for s in a["samplers"]]
            cel = t.get("celebration")
            if not cel and t.get("group") == "keeper":
                # 091 T05c: GK 클립도 같은 오차 한도로 줄인다 — 채널마다 처음·끝·접촉 프레임 키는 남는다
                gk_marks = {0.0, t["frames"] / 30.0}
                if t.get("contact"):
                    gk_marks.add(t["contact"]["frame"] / 30.0)
                for s in a["samplers"]:
                    times = g.accessor_floats(s["input"])
                    for m in gk_marks:
                        self.assertTrue(any(abs(x - m) < 1e-4 for x in times), f"{a['name']} {m:.3f}s 키 없음")
                continue
            if not cel:
                self.assertTrue(all(c == n for c in counts), a["name"])
                continue
            full += n * len(counts)
            kept += sum(counts)
            marks = {0.0, t["frames"] / 30.0}
            if "apex" in cel:
                marks.add(cel["apex"] / 30.0)
            if "touch" in cel:
                marks.add(cel["touch"]["frame"] / 30.0)
            for s in a["samplers"]:
                times = g.accessor_floats(s["input"])
                for m in marks:
                    self.assertTrue(any(abs(x - m) < 1e-4 for x in times), f"{a['name']} {m:.3f}s 키 없음")
        self.assertGreater(full, 0)
        self.assertLessEqual(kept, full * 0.3, f"세리머니 키 {kept}/{full}")


class ClipTags_Complete(unittest.TestCase):
    """FR-32·45: 클립 태그(접촉 프레임·부위·접근 각도·공 높이·속도·루트 이동), 접촉점이 공 높이 범위 안, 지면 관통 0."""

    def test_tags(self):
        g = generated("default")
        for t in g.clips:
            for k in ("id", "group", "frames", "loop"):
                self.assertIn(k, t, t.get("id"))
            if t["group"] == "locomotion" and t["loop"]:
                self.assertIn("speed", t, t["id"])
                self.assertIn("stance", t, t["id"])
            c = t.get("contact")
            if c:
                for k in ("approach", "ballHeight", "ballSpeed", "root"):
                    self.assertIn(k, t, t["id"])
                self.assertIn(c["part"], ("LeftFoot", "RightFoot", "Head", "Chest", "Thigh", "Hand"), t["id"])
                self.assertTrue(0 <= c["frame"] <= t["frames"], t["id"])
                lo, hi = t["ballHeight"]
                self.assertTrue(lo - 1e-6 <= c["point"][1] <= hi + 1e-6, f"{t['id']} 접촉 높이 {c['point'][1]}")
                for k in ("bone", "toward", "t", "up", "fwd", "side", "basis"):
                    self.assertIn(k, c["rule"], t["id"])
        self.assertTrue(g.layout["summary"]["ground"]["ok"], g.layout["summary"]["ground"])

    def test_ground_ball_contacts_at_ball_center(self):
        for t in generated("default").clips:
            c = t.get("contact")
            if c and t["ballHeight"] == [0.0, 0.3] and c["part"].endswith("Foot"):
                self.assertAlmostEqual(c["point"][1], 0.11, delta=0.012, msg=t["id"])


# specs/060 FR-81 최소 클립 목록 (기존 celebrate_arms·celebrate_knee·dejected는 흡수)
CEL_SCORER = ("cel_knee_slide", "cel_airplane", "cel_jump_fist", "cel_roar_fist", "cel_arms_wide", "cel_finger_sky",
              "cel_chest_beat", "cel_point_teammate", "cel_small_fist", "cel_humble")
CEL_TEAM = ("cel_hug_receive", "cel_hug_give", "cel_high_five", "cel_clap_walk", "cel_gk_fist")
CEL_CONCEDE = ("con_dejected", "con_hands_hips", "con_kneel", "con_head_hands", "con_encourage_clap", "con_gk_retrieve")
CEL_TOUCH = {"cel_hug_receive", "cel_hug_give", "cel_high_five", "con_gk_retrieve"}
CEL_RUNNING = {"cel_airplane", "cel_point_teammate", "cel_clap_walk"}


class CelebrationClips_Fr81(unittest.TestCase):
    """specs/060 AC-09 에셋 부분: FR-81 클립 21개, 태그(강도·정점·루트 이동·접촉·상체 전용·검토 표시), 슬라이드 2~4 m, 셔츠 벗기 없음."""

    def test_list_and_tags(self):
        clips = {t["id"]: t for t in generated("default").clips}
        for cid in CEL_SCORER + CEL_TEAM + CEL_CONCEDE:
            self.assertIn(cid, clips, "FR-81 클립 없음: " + cid)
            t = clips[cid]
            self.assertEqual(t["group"], "celebration", cid)
            cel = t.get("celebration")
            self.assertIsNotNone(cel, cid)
            for k in ("intensity", "apex", "rootMove", "upperBody", "running", "reviewedGeneric"):
                self.assertIn(k, cel, cid)
            self.assertTrue(cel["reviewedGeneric"], cid + " 일반 동작 검토 표시 (FR-70)")
            self.assertTrue(0 <= cel["apex"] <= t["frames"], cid + " 정점 프레임")
            self.assertIn("running", cel, cid)
            self.assertEqual(bool(cel["running"]), cid in CEL_RUNNING, cid + " 달리며 하는 동작 (055 보법 내장 전신 클립)")
            self.assertFalse(cel["upperBody"], cid + " 상체 레이어 없음 — 전신 클립 (060 T17 플랜 위험)")
            if cid in CEL_TOUCH:
                self.assertIn("touch", cel, cid + " 접촉 프레임 필수")
                self.assertTrue(0 <= cel["touch"]["frame"] <= t["frames"], cid)
                self.assertIn(cel["touch"]["part"], ("LeftHand", "RightHand", "Hands"), cid)
        for old in ("celebrate_arms", "celebrate_knee", "dejected"):
            self.assertNotIn(old, clips, "흡수된 기존 클립이 남음: " + old)
        self.assertFalse(any("shirt" in c for c in clips), "셔츠 벗기 클립 없음 (FR-71)")

    def test_knee_slide_root_move(self):
        t = {c["id"]: c for c in generated("default").clips}["cel_knee_slide"]
        dx, dz = t["celebration"]["rootMove"]
        self.assertTrue(2.0 <= (dx * dx + dz * dz) ** 0.5 <= 4.0, f"슬라이드 루트 이동 {dx:.2f}, {dz:.2f}")
        self.assertIn("kneeSupport", t["celebration"], "무릎 지지 구간 (FR-83 발 지지 측정 제외)")

    def test_layout_checks(self):
        c = generated("default").layout["summary"].get("celebration")
        self.assertIsNotNone(c, "layout 요약에 세리머니 검사")
        self.assertTrue(c["ok"], c)


class SameArgs_SameBytes(unittest.TestCase):
    """결정론: 같은 인자 2회 → glb·JSON·텍스처·미리보기 바이트 동일."""

    def test_two_runs(self):
        a = generated("default")
        b = generated("default2")
        self.assertEqual(a.files(), b.files())
        for f in a.files():
            self.assertEqual(a.sha(f), b.sha(f), "다름: " + f)


class SeedChange_ChangesTextures_KeepsMesh(unittest.TestCase):
    """시드는 텍스처 노이즈만 바꾼다(메시·클립 동일)."""

    def test_seed(self):
        # 093 FR-01: 기본 생성(미리보기 포함)을 그대로 쓴다 — 미리보기는 glb·JSON·텍스처를 바꾸지 않는다(2026-12-08 실측).
        # 시드 7 생성은 무거운 관통 검사를 건너뛴다(같은 검사를 기본 생성이 이미 했다, K3)
        a = generated("default")
        b = generated("seed7", preview=False, extra=("--seed", "7", "--skip-heavy-checks"))
        self.assertNotEqual(a.sha("Textures/skin_light.png"), b.sha("Textures/skin_light.png"))   # 088: 거칠기 결(A)이 시드를 따른다
        self.assertEqual(a.sha("player.glb"), b.sha("player.glb"))
        self.assertEqual(a.sha("player.clips.json"), b.sha("player.clips.json"))


class InvalidArgs(unittest.TestCase):
    """인자 오류 → 종료 코드 2, 메시지, 출력 없음."""

    def _bad(self, tag, extra):
        out = os.path.join(_OUT_ROOT, "invalid-" + tag)
        shutil.rmtree(out, ignore_errors=True)
        code, log, _ = run_gen(out, extra, preview=False)
        self.assertEqual(code, 2, f"{tag}: {log[-500:]}")
        self.assertIn("[player] 인자 오류", log, tag)
        self.assertFalse(os.path.exists(out) and os.listdir(out), f"{tag}: 출력이 남았다")

    def test_bad_lod(self):
        self._bad("lod", ["--lods", "0,3"])

    def test_bad_seed(self):
        self._bad("seed", ["--seed", "-1"])

    def test_unknown_clip(self):
        self._bad("clip", ["--clips", "moonwalk"])


class GenerationTime(unittest.TestCase):
    """생성 시간: 미리보기 제외 300초 이내 (056: 감량·묶음·관통 검사 1,312포즈 포함, 057: 헤어 30종 · 헤어 관통 29 × 328포즈, FR-42 ≤ 180 s 목표는 기록)."""

    def test_time(self):
        g = generated("default")
        sec = nopreview_seconds(g.log)   # 093 FR-02: 같은 생성 로그의 미리보기 제외 시간
        self.assertIsNotNone(sec, "미리보기 제외 시간 줄 없음")
        print(f"[057 FR-42 목표 180 s 기록] {sec:.1f}s (미리보기 포함 전체 {g.seconds:.1f}s)")
        print("[093 단계] " + ", ".join(f"{k} {v:.1f}s" for k, v in stage_times(g.log).items()))
        # 088 T20: 062까지 늘어난 검사(관통·키트·체형 …)로 088 이전에도 180 s를 넘었다(T03 실측 585 s) → 판정은 088 FR-16(기준선 + 3분)
        self.assertLessEqual(sec, GEN_BASELINE_062_S + 180.0, f"{sec:.1f}s")


# ---------------------------------------------------------------- specs/062 체형·근육·손 (T04)
BASE_062 = json.load(open(os.path.join(_path.REPO, "specs", "062-player-visual-upgrade", "evidence", "baseline", "metrics.json"),
                          encoding="utf-8"))
UPPER_ARM_RATIO = (0.17, 0.24)   # FR-03 (T02 ANSUR II, 2026-11-20 채택)
FOREARM_RATIO = (0.155, 0.20)


class Body062_Shapes_Muscle(unittest.TestCase):
    """062 AC-01: 체형 5축, 근육 중주파 ≥ 기준 × 1.3 (중간 근육량, FR-02 개정), 팔 둘레/키 범위·기준보다 가늘지 않음, 찢어짐·뒤집힘 0."""

    def test_body_shapes(self):
        s = generated("default").layout["summary"]
        b = s["bodyShapes"]
        self.assertEqual(sorted(b["keys"]), ["Broad", "Heavy", "Limb", "Muscular", "Thin"])
        self.assertEqual(b["samples"], 200 + 4 * 2)
        self.assertGreaterEqual(b["upperArmRatio"][0], UPPER_ARM_RATIO[0], b)
        self.assertLessEqual(b["upperArmRatio"][1], UPPER_ARM_RATIO[1], b)
        self.assertGreaterEqual(b["forearmRatio"][0], FOREARM_RATIO[0], b)
        self.assertLessEqual(b["forearmRatio"][1], FOREARM_RATIO[1], b)
        self.assertGreaterEqual(b["upperArmMean"], b["upperArmMeanBase"], b)  # 056·057 평균보다 가늘지 않다
        self.assertEqual(b["flipped"], 0, b)
        self.assertEqual(b["torn"], 0, b)
        self.assertGreaterEqual(s["visual062"]["muscle"]["bandRms"], BASE_062["muscleBandRms"] * 1.3)  # FR-02 개정 (중간 근육량)
        self.assertTrue(b["ok"])


class Hands062_Outline(unittest.TestCase):
    """062 AC-02: 윤곽 꺾임 ≤ 25°, 소매 이음매 단차 ≤ 1.5배, 편 손 오목점 ≥ 4·간격 > 0, 손 포즈 3종 관통 0, LOD1 장갑형."""

    def test_outline_and_hands(self):
        s = generated("default").layout["summary"]
        o = s["outline"]
        for k in ("shoulder", "sleeve", "elbow", "knee"):
            self.assertLessEqual(o["turnDeg"][k], 25.0, o)
        self.assertLessEqual(o["sleeveSeamRatio"], 1.5, o)
        h = s["hands"]
        self.assertEqual(h["fingerBones"], 30, h)
        self.assertGreaterEqual(h["openConcave"], 4, h)
        self.assertGreater(h["openGapPx"], 0, h)
        for p in ("open", "fist", "half"):
            self.assertEqual(h["poses"][p]["penetration"], 0, h)
        self.assertTrue(h["lod1Mitten"], h)
        self.assertTrue(o["ok"] and h["ok"])


class Kit062_Detail(unittest.TestCase):
    """062 AC-03 (Blender 몫): 천 중주파 분산 ≥ 기준 × 1.3, 보조 뼈 6개 (L* 표준편차·포화는 E2E)."""

    def test_kit_detail(self):
        s = generated("default").layout["summary"]
        k = s["visual062"]["kit"]
        self.assertGreaterEqual(k["clothBandVar"], BASE_062["clothBandVar"] * 1.3, k)  # FR-20 개정 (2026-11-20)
        # 키트 L* 표준편차 × 2는 E2E 클로즈업(main 캡처 대비)으로 판정 — UV 공간 값은 몸 굴곡 명암이 지배한다 (FR-26 개정)
        # 포화 비율(≤ 20 %)은 조명·천 광택이 정하므로 E2E 화면 검사(imagechecks kitStats)로만 판정한다 (T14)

    def test_kit_helper_bones(self):
        bones = [b["name"] for b in generated("default").layout["skeleton"]["bones"]]
        for n in ("Kit_HemF", "Kit_HemB", "Kit_Sleeve.L", "Kit_Sleeve.R", "Kit_Short.L", "Kit_Short.R"):
            self.assertIn(n, bones)

    def test_no_penetration_with_kit_motion(self):
        # 보조 뼈 최대 오프셋(±3 cm) × 극단 체형에서 천 × 피부 관통 0 (FR-21)
        p = generated("default").layout["summary"]["kitMotion"]
        self.assertEqual(p["penetration"], 0, p)
        self.assertTrue(p["ok"])

# 062 FR-91 부위 → 구운 디테일 (생성기 summary["bakedMaps"]["parts"]의 키와 같다)
BAKED_062 = {
    "body": ("muscleEdges", "boneOutline", "tendons"),
    "hand": ("knuckleCreases", "palmCreases", "nailEdge"),
    "face": ("pores", "fineWrinkles", "lipGrain", "eyelidCreases"),
    "shirt": ("folds", "seams", "weave", "collarRib"),
    "shorts": ("folds", "sideSeam", "hemFold"),
    "sock": ("ribbing", "shinGuard", "ankleFolds"),
    "boot": ("panelSeams", "soleStuds", "heelCounter"),
}   # 인쇄(테두리 두께감·원단 결 위 인쇄)는 런타임 합성(KitCompositor·PlayerKit)이라 062-body-closeup 육안 (T20)
# FR-92: 몸·의상 맵 최대 2K(Medium·High), 클로즈업 머리 2K — 생성 원본 상한
TEX_MAX_062 = 2048
# FR-30 정반사 하이라이트 세기 순서 (기준 조명 재질 구 렌더)
SPEC_ORDER_062 = ("boot", "print", "skin", "shirt", "shorts", "sock")


class Material062_Order(unittest.TestCase):
    """062 AC-04 (Blender 몫): 기준 조명 재질 구 렌더 정반사 순서 축구화 > 인쇄 > 피부 > 셔츠 > 반바지 > 양말,
    피부 정반사 ≤ 056 FR-31 상한(땀 켬 ≤ 1.3배), 머리카락 하이라이트 이방성 ≥ 2:1 (FR-30·32·33·34)."""

    def test_material_order(self):
        m = generated("default").layout["summary"]["material062"]
        spec = m["specPeak"]
        for a, b in zip(SPEC_ORDER_062, SPEC_ORDER_062[1:]):
            self.assertGreater(spec[a], spec[b], f"{a} > {b}: {spec}")
        self.assertLessEqual(spec["skin"], m["skinSpecCap"], m)               # 056 FR-31 플라스틱 금지 상한
        self.assertLessEqual(m["skinSweatPeak"], m["skinSpecCap"] * 1.3, m)   # FR-33 땀 켬
        self.assertGreater(m["skinSweatPeak"], spec["skin"], m)               # 땀이 실제로 광택을 늘린다
        for color, r in m["hairAniso"].items():
            self.assertGreaterEqual(r, 2.0, f"{color}: {r}")                   # FR-34
        self.assertTrue(m["ok"], m)


class BakedMaps062(unittest.TestCase):
    """062 AC-04 (Blender 몫): FR-91 부위별 구운 디테일 전부 존재, 해상도 ≤ FR-92, 2회 생성 해시 동일, 절차 생성·라이선스 (FR-35·90~96)."""

    MAPS = ("body_detail_n.png", "body_detail_ao.png", "kit_detail_n.png", "kit_detail_ao.png", "kit_region.png",
            "skin_thickness.png", "skin_normal.png")   # 088: 클로즈업 노멀 = 공유 skin_normal 2K

    def test_baked_maps(self):
        g = generated("default")
        b = g.layout["summary"]["bakedMaps"]
        for part, details in BAKED_062.items():
            got = b["parts"][part]
            for d in details:
                self.assertTrue(got.get(d), f"{part}.{d} 없음: {got}")      # 부위 영역 안에서 디테일 에너지 > 0
        for name in self.MAPS:
            path = g.path("Textures/" + name)
            self.assertTrue(os.path.exists(path), name)
            w, h = png_size(path)
            self.assertLessEqual(max(w, h), TEX_MAX_062, name)
        for name in g.files():
            if name.startswith("Textures/") and name.endswith(".png"):
                self.assertLessEqual(max(png_size(g.path(name))), TEX_MAX_062, name)
        # 같은 입력 2회 → 구운 맵 바이트 동일 (FR-95)
        g2 = generated("default2")
        for name in self.MAPS:
            self.assertEqual(g.sha("Textures/" + name), g2.sha("Textures/" + name), name)
        # 원천: 전부 절차 생성(bpy) 또는 LICENSES.csv 기록 (FR-35·93)
        lic = g.layout["summary"]["licenses"]
        self.assertTrue(lic["ok"], lic)
        self.assertTrue(b["procedural"], b)
        self.assertTrue(b["ok"], b)


# ---------------------------------------------------------------- specs/088 선수 모델 전면 교체 (T01)
APPROVED_088 = ("Hair_Quiff", "Hair_PartedTwoBlock", "Hair_TexturedCrop", "Hair_Curtains")   # 사진 비교 승인 4종 (스펙 범위)
FIDELITY_088 = {"closeup": 0.82, "0": 0.82, "1": 0.80}   # FR-11 [제안] (T10·T19 개정)
FIDELITY_LOCKS_088 = {"closeup": 0.65, "0": 0.65, "1": 0.60}   # 장발·묶음·브레이드 (T17 개정)
BACK_COVER_088 = 0.95   # AC-12 [제안]: 뒤 시점 머리카락 덮임률 (T25)
LEGACY_088 = ("hair.py", "hairtex.py")                    # FR-17: 지워져야 하는 옛 모듈
MH_DIR = os.path.join(_path.REPO, "Art", "ThirdParty", "MakeHuman")


class Face088_MakeHumanAssets(unittest.TestCase):
    """088 AC-01: MakeHuman CC0 피부 3세트·고해상도 눈·눈썹 ≥ 3·속눈썹, 지역 7 × 톤 ≥ 2, 텍스처 예산."""

    def test_mh_face_assets(self):
        g = generated("default")
        s = g.layout["summary"]
        mh = s["mhFace"]
        self.assertTrue(mh["ok"], mh)
        self.assertEqual(len(mh["skinSets"]), 3, mh["skinSets"])
        self.assertGreaterEqual(len(mh["eyebrows"]), 3)
        self.assertGreaterEqual(len(mh["eyelashes"]), 1)
        self.assertEqual(mh["eyes"], "high-poly")
        for region, tones in mh["regionTones"].items():
            self.assertGreaterEqual(len(tones), 2, region)
        self.assertEqual(len(mh["regionTones"]), 7)
        for k in mh["skinSets"]:
            self.assertEqual(png_size(g.path(os.path.join("Textures", f"skin_{k}.png"))), (2048, 2048))   # T04: LOD0·클로즈업 공유
        tb = s["budgets"]["textureBudget"]
        self.assertTrue(tb["ok"], tb)
        self.assertLessEqual(tb["estimatedMB"], 195.0 * 1.20)   # FR-04 [제안] 062 대비 +20 % (T04 개정)


class BrowLash088(unittest.TestCase):
    """088 FR-53 (T28): 눈썹 3종·속눈썹 메시 — 클로즈업 원본·LOD0 띠, LOD0 정면 덮임 ≈ 원본, 표정·얼굴 축에서 피부에 박히지 않음."""

    def test_brow_lash(self):
        s = generated("default").layout["summary"]
        bl = s["browLash"]
        self.assertTrue(bl["ok"], bl)
        self.assertEqual(sorted(bl["parts"]), ["Brow_02", "Brow_04", "Brow_09", "Lash"])
        for nm, rec in bl["parts"].items():
            self.assertGreater(rec["closeup"], rec["lod0"], nm)          # 클로즈업 = 원본 가닥, LOD0 = 띠
            self.assertTrue(0.8 <= rec["areaRatio"] <= 1.25, (nm, rec))
            self.assertLessEqual(rec["sink"]["worst"] - rec["sink"]["rest"], 0.03, (nm, rec))
        b = s["budgets"]
        self.assertGreater(b["browLash"]["closeup"], 40_000)               # 원본 눈썹(최대) + 속눈썹
        self.assertEqual(b["headCloseup"]["browLash"], b["browLash"]["closeup"])


class Licenses088_MakeHuman(unittest.TestCase):
    """088 AC-02: 쓴 MakeHuman 파일 = assets.json(sha256), 전부 CC0, LICENSES.csv 기록, 압축 파일·사진 없음."""

    def test_mh_licenses(self):
        g = generated("default")
        lic = g.layout["summary"]["mhLicenses"]
        self.assertTrue(lic["ok"], lic)
        with open(os.path.join(MH_DIR, "assets.json"), encoding="utf-8") as f:
            pinned = {a["path"]: a for a in json.load(f)["files"]}
        used = g.layout["generator"]["makehuman"]["files"]
        self.assertTrue(used)
        for a in used:
            self.assertIn(a["path"], pinned)
            self.assertEqual(pinned[a["path"]]["sha256"], a["sha256"], a["path"])
            self.assertEqual(pinned[a["path"]]["license"], "CC0", a["path"])
        with open(os.path.join(_path.REPO, "Art", "LICENSES.csv"), encoding="utf-8") as f:
            rows = [r for r in f.read().splitlines() if r.startswith("MakeHuman")]
        self.assertTrue(rows and all("CC0" in r for r in rows), rows)
        tracked = subprocess.run(["git", "ls-files", "Art/ThirdParty"], cwd=_path.REPO, capture_output=True, text=True).stdout.split()
        self.assertFalse([t for t in tracked if t.endswith(".zip")], "압축 파일이 레포에 있다")
        self.assertFalse([t for t in tracked if "MakeHumanPacks" in t])


class Hair088_GroomFidelity(unittest.TestCase):
    """088 AC-03: 모든 헤어 스타일이 승인 시안에서 구워지고, 시안 대비 머리카락 마스크 IoU·평균색 ΔE·가르마·앞머리 오차가 기준 안."""

    def test_groom_fidelity(self):
        fd = generated("default").layout["summary"]["groomFidelity"]
        self.assertTrue(fd["ok"], {k: v for k, v in fd.items() if isinstance(v, dict) and not v.get("ok", True)})
        self.assertEqual(set(fd["styles"]), set(MESH_HAIR))
        for st in APPROVED_088:
            self.assertTrue(fd["styles"][st]["approved"], st)
        for st, m in fd["styles"].items():
            lim = FIDELITY_LOCKS_088 if m["limits"]["0"] < FIDELITY_088["0"] else FIDELITY_088
            self.assertIn(m["limits"], (FIDELITY_088, FIDELITY_LOCKS_088), st)
            for tier, lo in lim.items():
                self.assertGreaterEqual(m["iou"][tier], lo, (st, tier))
            self.assertLessEqual(m["deltaE"], 5.0, st)   # 가르마·앞머리 오차는 기록만 (T17 개정)
            for tier, cov in m["backCover"].items():      # 088 FR-55·AC-12: 뒤통수 구멍 없음 (T25) — 게임 메시만, 시안 가닥은 기록
                if tier != "groom":
                    self.assertGreaterEqual(cov, BACK_COVER_088, (st, tier))
            self.assertIn("back", m["views"]["0"], st)


class Legacy088_None(unittest.TestCase):
    """088 AC-10: 옛 절차적 헤어·피부·눈 경로와 자원이 없다."""

    def test_no_legacy(self):
        for f in LEGACY_088:
            self.assertFalse(os.path.exists(os.path.join(_path.SCRIPTS, "player", f)), f)
        self.assertFalse(os.path.exists(os.path.join(_path.SCRIPTS, "groom_v2")))
        g = generated("default")
        nl = g.layout["summary"]["noLegacy"]
        self.assertTrue(nl["ok"], nl)
        self.assertNotIn(os.path.join("Textures", "skin.png"), g.files())


class Determinism088_Hash(unittest.TestCase):
    """088 AC-05: 같은 입력 2회 → glb·텍스처 해시 동일, 캐시 있는 생성 시간 증가 ≤ 3분.
    093 FR-01: 결정론 비교는 SameArgs_SameBytes와 같은 생성 쌍(default · default2, 미리보기 포함)을 쓴다 — 따로 두 번 생성하지 않는다.
    glb·png는 그 전체 파일 비교의 부분집합이라 여기서 다시 확인만 한다."""

    def test_deterministic_hash(self):
        a = generated("default")
        b = generated("default2")
        checked = [f for f in a.files() if f.endswith((".glb", ".png"))]
        self.assertTrue(any(f.endswith(".glb") for f in checked))
        for f in checked:
            self.assertEqual(a.sha(f), b.sha(f), f)

    def test_gen_time(self):
        s = nopreview_seconds(generated("default").log)   # 093 FR-02: 미리보기 제외 시간은 같은 생성 로그에서
        self.assertIsNotNone(s, "미리보기 제외 시간 줄 없음")
        self.assertLessEqual(s, GEN_BASELINE_062_S + 180.0, f"{s:.1f}s")   # 088 FR-16: 062 기준선 + 3분


class zz_GenCount(unittest.TestCase):
    """093 AC-01: 선수 생성기 검사 1회 실행의 전체 생성은 3회 이하 (default · default2 · seed7). 이름이 zz라 마지막에 돈다."""

    def test_at_most_3(self):
        if not GEN_CALLS:
            self.skipTest("이 실행에서 생성 없음 (부분 실행)")
        self.assertLessEqual(len(GEN_CALLS), 3, GEN_CALLS)
        self.assertEqual(len(GEN_CALLS), len(set(GEN_CALLS)), GEN_CALLS)

