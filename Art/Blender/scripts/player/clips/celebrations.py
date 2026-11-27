"""골 세리머니 클립 (specs/060 FR-80~83). 기존 celebrate_arms·celebrate_knee·dejected는 여기로 흡수됐다 (FR-13).

전부 일반 동작이다 — 실존 선수 시그니처·도발·정치·종교 상징·음주 흉내 없음, 셔츠 벗기 없음 (FR-70·71).
태그 celebration = {
  intensity: explosive|normal|restrained|humble|team|conceding,
  apex: 정점 프레임 (무릎 슬라이드 멈춤·점프 정점·팔 자세 완성 — 060 계획의 정점 시각에 맞춘다),
  rootMove: [x, z] m (클립이 가정하는 시뮬 루트 이동 — 무릎 슬라이드만 0이 아님. 클립 자체는 제자리, 루트는 시뮬 기록),
  running: 055 보법을 넣은 달리며 하는 동작 (상체 레이어가 없어 전신 클립, FR-83 하체 기준은 보법 그대로),
  upperBody: false (상체 전용 레이어 없음 — 060 플랜 위험 항목대로 전신 클립),
  reviewedGeneric: true (일반 동작 검토 표시, FR-70),
  touch: {frame, part} 접촉(포옹·하이파이브·공 꺼내기, FR-82), kneeSupport: [시작, 끝] 무릎 지지 구간 (발 지지 측정 제외, FR-83)
}
"""
import math

from . import base as B
from . import poses as P
from .actions import _clip

M = P.merged

# 자주 쓰는 팔 (down, flex, elbow) — poses.py 문법
ARM_SIDE = (33.0, 5.0, 15.0)
ARMS_UP_V = (-60.0, 160.0, 20.0)        # 두 팔 V자로 위
ARMS_WIDE = (-45.0, 0.0, 6.0)           # 옆으로 수평
ARM_FIST_UP = (40.0, 180.0, 0.0, 60.0)  # 한 팔 주먹 머리 위로 (손 2.09 m)
ARM_ROAR = (35.0, -20.0, 120.0, 90.0)   # 팔꿈치는 옆구리 뒤, 주먹은 가슴 아래 앞으로 당김 (손 중심 높이 1.22 m·앞 0.30 m, 2026-11-27 재조정 — 이전 값은 손 1.03 m로 허리 아래에 낮았다)
ARM_POINT_SKY = (-10.0, 150.0, 25.0)    # 검지로 하늘
ARM_CHEST = (-10.0, 20.0, 140.0, 90.0, 40.0)  # (왼팔) 팔꿈치는 옆 가슴 높이(1.28 m), 위팔을 안쪽으로 40° 비틀어 팔뚝이 가슴 앞을 수평으로 가로지르고 주먹은 왼쪽 가슴 앞 (주먹 중심 x −0.11·높이 1.3 m·앞 약 0.24 m — 손가락이 셔츠에 닿지 않게, 2026-11-27 — twist 값 추가 전에는 주먹이 가슴까지 못 왔다)
ARM_CHEST_OFF = (-10.0, 20.0, 115.0, 90.0, 30.0)  # 두드리기 사이 주먹을 가슴에서 뗌
ARM_SIDE_CAP5 = (33.0, 5.0, 15.0, 27.0, 0.0)  # ARM_SIDE_CAP의 5값판 — twist 키와 보간할 때 (poses.blend zip)
ARM_POINT = (40.0, 70.0, 45.0, 60.0)    # 앞으로 가리킴 (손 어깨 높이 1.46 m, 앞 0.61 m)
ARM_SMALL = (40.0, -10.0, 75.0, 60.0)   # 허리 높이 주먹 (손 0.99 m)
ARM_SMALL2 = (40.0, -5.0, 85.0, 60.0)
ARM_PALMS = (40.0, 0.0, 105.0, 60.0)    # 손바닥을 가슴 높이로 (손 1.23 m, 앞 0.35 m)
ARM_HUG = (40.0, 50.0, 70.0, 60.0)      # 앞으로 감싸 안기 — cap 경첩(팔꿈치 수평 굽힘)으로 두 손이 안쪽으로 모인다 (손바닥 ±0.2 m, 앞 0.58 m)
ARM_HUG_LOW = (40.0, 50.0, 60.0, 60.0)  # 받아 안기 (조금 낮게, 손바닥 높이 1.23 m)
# 포옹 클립은 모든 키의 팔을 cap 4값으로 둔다 — 보간이 3값·4값 키를 섞으면 cap이 빠진다(poses.blend의 zip)
ARM_SIDE_CAP = (33.0, 5.0, 15.0, 27.0)  # 차렷에 가까운 팔 (cap = 기본 내림 상한, 팔꿈치 = 실제 굴곡)
ARM_OPEN_CAP = (20.0, 55.0, 20.0, 60.0) # 안으려고 벌린 팔
ARM_HIGH_FIVE = (30.0, 120.0, 60.0, 60.0) # 한 손 앞 위로 (손 1.93 m)
ARM_HIGH_FIVE_UP = (30.0, 100.0, 80.0, 60.0)
ARM_LOW_CAP = (35.0, 30.0, 40.0, 60.0)
ARM_CLAP_A = (45.0, 40.0, 60.0, 90.0)   # 박수 — 벌림 (두 손 간격 0.34 m, 앞 0.55 m — 팔꿈치는 몸통 밖)
ARM_CLAP_B = (60.0, 40.0, 60.0, 90.0)   # 박수 — 맞댐 (두 손 간격 0.10 m, 앞 0.54 m)
ARM_HIPS = (5.0, -25.0, 115.0)          # 손 허리
ARM_HEAD = (-45.0, 150.0, 140.0)        # 머리 감싸기
ARM_REACH_LOW = (-10.0, 75.0, 12.0)     # 아래로 뻗기 (공 꺼내기)


def _cel(id_, frames, keys, intensity, apex, root_move=(0.0, 0.0), running=False, touch=None, knee=None, loop=False):
    tl = P.timeline(keys)
    tag = {"intensity": intensity, "apex": apex, "rootMove": [float(root_move[0]), float(root_move[1])],
           "running": running, "upperBody": False, "reviewedGeneric": True}
    if touch is not None:
        tag["touch"] = {"frame": touch[0], "part": touch[1]}
    if knee is not None:
        tag["kneeSupport"] = [knee[0], knee[1]]
    return B.Clip(id_, "celebration", frames, lambda t: P.grounded(tl(t * 30.0)), loop=loop, celebration=tag)


def _gait_cel(id_, gait_name, intensity, arms, spine=None, head=None, touch=None):
    """055 보법에 팔·상체만 바꾼 달리며 하는 동작 (FR-83: 하체는 보법 그대로). arms(phase) → (armL, armR)."""
    from . import gait as G
    g = G.GAITS[gait_name]
    gg = G._Gait(g, 0)
    frames = g["frames"]

    def sample(t):
        ph = (t * 30.0 / frames) % 1.0
        k = G.gait_keypose(gg, ph)
        aL, aR = arms(ph)
        k["armL"], k["armR"] = aL, aR
        if spine is not None:
            k["spine"] = spine
        if head is not None:
            k["head"] = head
        return P.to_pose(k)
    tag = {"intensity": intensity, "apex": frames // 2, "rootMove": [0.0, 0.0], "running": True, "upperBody": False,
           "reviewedGeneric": True, "gait": gait_name}
    if touch is not None:
        tag["touch"] = {"frame": touch[0], "part": touch[1]}
    return B.Clip(id_, "celebration", frames, sample, loop=True, speed=round(g["v"], 4), dir=0, celebration=tag)


# ── 득점자 (FR-12) ──

def knee_slide():
    """달리던 속도로 두 무릎을 꿇고 미끄러지며 상체를 젖히고 두 팔을 벌림. 루트 이동 3 m(슬라이드 2~4 m 가운데)은 시뮬이 옮긴다."""
    frames = 54
    run_in = M(P.READY, hips=(0.0, -0.10, 0.05), spine=(18.0, 0.0, 0.0), armL=(10.0, 40.0, 80.0), armR=(10.0, 40.0, 80.0),
               ikL=(-0.14, 0.30, 0.05, -8.0), ikR=(0.14, -0.20, 0.10, 8.0))
    drop = M(P.STAND, hips=(0.0, -0.42, -0.05), spine=(5.0, 0.0, 0.0), head=(-10.0, 0.0),
             legL=(10.0, 100.0, 35.0, 8.0, 0.0), legR=(10.0, 100.0, 35.0, 8.0, 0.0), armL=ARMS_WIDE, armR=ARMS_WIDE)
    slide = M(drop, hips=(0.0, -0.46, -0.12), spine=(-28.0, 0.0, 0.0), head=(-35.0, 0.0), armL=(-55.0, 40.0, 10.0), armR=(-55.0, 40.0, 10.0))
    hold = M(slide, spine=(-32.0, 0.0, 0.0), head=(-40.0, 0.0))
    keys = [(0, run_in), (8, drop), (34, slide), (frames, hold)]
    return _cel("cel_knee_slide", frames, keys, "explosive", 34, root_move=(0.0, 3.0), knee=(8, frames))


def jump_fist():
    """멈춰 서며 한 번 뛰어올라 오른 주먹을 머리 위로 (T19 캡처 뒤 팔 값 재조정 — cap 4값, 손 높이 2.1 m)."""
    frames = 36
    ready = M(P.READY, armL=ARM_SIDE_CAP, armR=ARM_SIDE_CAP)
    crouch = M(P.READY, hips=(0.0, -0.18, 0.0), spine=(20.0, 0.0, 0.0), armR=ARM_ROAR, armL=ARM_SIDE_CAP)
    up = M(P.STAND, hips=(0.0, 0.30, 0.0), spine=(-10.0, 0.0, 0.0), head=(-25.0, 0.0), armR=ARM_FIST_UP, armL=ARM_LOW_CAP,
           ikL=(-0.12, -0.05, 0.32, -6.0), ikR=(0.12, 0.05, 0.28, 6.0))
    land = M(P.READY, hips=(0.0, -0.14, 0.0), armR=ARM_FIST_UP, armL=ARM_SIDE_CAP)
    keys = [(0, ready), (8, crouch), (16, up), (26, land), (frames, M(P.STAND, armR=ARM_FIST_UP, armL=ARM_SIDE_CAP))]
    return _cel("cel_jump_fist", frames, keys, "explosive", 16)

def roar_fist():
    """멈춰 서서 두 주먹을 배 앞으로 당기며 상체를 숙임 (cap 4값)."""
    frames = 40
    ready = M(P.READY, armL=ARM_SIDE_CAP, armR=ARM_SIDE_CAP)
    roar = M(P.STAND, hips=(0.0, -0.12, 0.0), spine=(28.0, 0.0, 0.0), head=(-15.0, 0.0), armL=ARM_ROAR, armR=ARM_ROAR,
             ikL=(-0.20, 0.05, 0.0, -12.0), ikR=(0.20, 0.0, 0.0, 12.0))
    keys = [(0, ready), (12, roar), (26, M(roar, spine=(32.0, 0.0, 0.0))), (frames, roar)]
    return _cel("cel_roar_fist", frames, keys, "normal", 12)

def arms_wide():
    """관중 쪽을 보고 두 팔을 넓게 벌려 섬 (기존 celebrate_arms 재작업)."""
    frames = 40
    # 2026-11-27: 수평으로 편 팔이 T-포즈처럼 보여 수평보다 위로 들고(손 1.65 m) 팔꿈치를 굽히고 가슴을 더 젖힘
    wide = M(P.STAND, spine=(-12.0, 0.0, 0.0), head=(-20.0, 0.0), armL=(-60.0, 30.0, 25.0), armR=(-60.0, 30.0, 25.0))
    keys = [(0, P.STAND), (14, wide), (frames, M(wide, head=(-22.0, 0.0)))]
    return _cel("cel_arms_wide", frames, keys, "normal", 14)


def finger_sky():
    frames = 40
    sky = M(P.STAND, spine=(-6.0, 0.0, 0.0), head=(-35.0, 0.0), armL=ARM_POINT_SKY, armR=ARM_POINT_SKY)
    keys = [(0, P.STAND), (14, sky), (frames, sky)]
    return _cel("cel_finger_sky", frames, keys, "normal", 14)


def chest_beat():
    """왼 주먹으로 가슴 왼쪽을 두 번 두드림 (엠블럼 가리키기·입맞춤 없음, FR-12). 왼팔은 위팔 비틀림(twist)으로 팔뚝이 가슴을 가로지른다."""
    frames = 40
    stand = M(P.STAND, armL=ARM_SIDE_CAP5, armR=ARM_SIDE_CAP)
    near = M(P.STAND, head=(-8.0, 0.0), armL=ARM_CHEST, armR=ARM_SIDE_CAP)
    off = M(near, armL=ARM_CHEST_OFF)
    keys = [(0, stand), (10, near), (16, off), (22, near), (28, off), (frames, near)]
    return _cel("cel_chest_beat", frames, keys, "normal", 22)

def small_fist():
    frames = 30
    stand = M(P.STAND, armL=ARM_SIDE_CAP, armR=ARM_SIDE_CAP)
    fist = M(P.STAND, spine=(8.0, 0.0, 0.0), armR=ARM_SMALL, armL=ARM_SIDE_CAP)
    keys = [(0, stand), (8, fist), (14, M(fist, armR=ARM_SMALL2)), (frames, stand)]
    return _cel("cel_small_fist", frames, keys, "restrained", 8)

def humble():
    """두 손바닥을 가슴 높이로 들어 보이고 고개를 숙임, 달리지 않음 (자제, FR-12)."""
    frames = 45
    stand = M(P.STAND, armL=ARM_SIDE_CAP, armR=ARM_SIDE_CAP)
    h = M(P.STAND, head=(28.0, 0.0), spine=(6.0, 0.0, 0.0), armL=ARM_PALMS, armR=ARM_PALMS)
    keys = [(0, stand), (14, h), (frames, h)]
    return _cel("cel_humble", frames, keys, "humble", 14)

def airplane():
    """두 팔을 옆으로 펴고 몸을 기울이며 달림 — 하체 jog 보법 (FR-12·83)."""
    return _gait_cel("cel_airplane", "jog", "explosive", lambda ph: ((-42.0, 0.0, 6.0), (-42.0, 0.0, 6.0)),
                     spine=(8.0, 0.0, 12.0), head=(-10.0, 0.0))


def point_teammate():
    """어시스트 동료를 한 팔로 가리키며 그쪽으로 걸어감 — 하체 walk 보법."""
    return _gait_cel("cel_point_teammate", "walk", "normal", lambda ph: (ARM_SIDE_CAP, ARM_POINT), head=(-5.0, 0.0))


# ── 득점 팀 (FR-41~43) ──

def hug_receive():
    """득점자가 다가온 동료를 받아 안음 (접촉 = 손이 상대 등·어깨에 닿는 프레임)."""
    frames = 45
    stand = M(P.STAND, armL=ARM_SIDE_CAP, armR=ARM_SIDE_CAP)
    open_ = M(P.STAND, armL=ARM_OPEN_CAP, armR=ARM_OPEN_CAP, head=(-10.0, 0.0))
    wrap = M(P.STAND, spine=(6.0, 0.0, 0.0), armL=ARM_HUG_LOW, armR=ARM_HUG_LOW, head=(5.0, 0.0))
    keys = [(0, stand), (10, open_), (20, wrap), (frames, wrap)]
    return _cel("cel_hug_receive", frames, keys, "team", 20, touch=(20, "Hands"))


def hug_give():
    """동료가 득점자를 감싸 안음 (정면·옆·등 자리 공통, 루트 방향은 3D가 득점자 쪽으로 맞춘다)."""
    frames = 45
    ready = M(P.READY, armL=ARM_SIDE_CAP, armR=ARM_SIDE_CAP)
    reach = M(P.STAND, spine=(8.0, 0.0, 0.0), armL=ARM_OPEN_CAP, armR=ARM_OPEN_CAP)
    wrap = M(P.STAND, spine=(8.0, 0.0, 0.0), head=(10.0, 0.0), armL=ARM_HUG, armR=ARM_HUG)  # 상체 숙임 8° — 포옹 간격 0.75 m에서 가슴이 겹치지 않게
    keys = [(0, ready), (10, reach), (18, wrap), (frames, wrap)]
    return _cel("cel_hug_give", frames, keys, "team", 18, touch=(18, "Hands"))


def high_five():
    frames = 30
    stand = M(P.STAND, armL=ARM_SIDE_CAP, armR=ARM_SIDE_CAP)
    raise_ = M(P.STAND, armR=ARM_HIGH_FIVE_UP, armL=ARM_SIDE_CAP)
    hit = M(P.STAND, armR=ARM_HIGH_FIVE, armL=ARM_SIDE_CAP, spine=(-4.0, 0.0, 0.0))
    keys = [(0, stand), (8, raise_), (13, hit), (20, M(P.STAND, armR=ARM_LOW_CAP, armL=ARM_SIDE_CAP)), (frames, stand)]
    return _cel("cel_high_five", frames, keys, "restrained", 13, touch=(13, "RightHand"))

def clap_walk():
    """손뼉을 치며 걸어감 — 하체 walk 보법 (박수 복귀·비합류 동료, FR-12·42)."""
    def arms(ph):
        w = 0.5 + 0.5 * math.cos(ph * 4.0 * math.pi)  # 보행 주기 한 번에 박수 두 번
        a = tuple(x + (y - x) * w for x, y in zip(ARM_CLAP_A, ARM_CLAP_B))
        return a, a
    return _gait_cel("cel_clap_walk", "walk", "restrained", arms, head=(-5.0, 0.0))


def gk_fist():
    """득점 팀 GK: 제자리 주먹 흔들기 (포효 주먹 불끈 약화형, FR-43)."""
    frames = 40
    f = M(P.STAND, spine=(10.0, 0.0, 0.0), armL=(10.0, 50.0, 115.0), armR=(10.0, 50.0, 115.0), head=(-10.0, 0.0))
    g = M(f, armL=(15.0, 60.0, 125.0), armR=(15.0, 60.0, 125.0))
    keys = [(0, P.STAND), (10, f), (18, g), (26, f), (frames, g)]
    return _cel("cel_gk_fist", frames, keys, "team", 10)


# ── 실점 팀 (FR-50~54) ──

def dejected():
    """실망: 고개 숙이고 양손을 허벅지 앞으로 늘어뜨림 (기존 dejected 재작업)."""
    frames = 60
    d = M(P.STAND, head=(35.0, 0.0), spine=(14.0, 0.0, 0.0), armL=(28.0, 15.0, 30.0), armR=(28.0, 15.0, 30.0))
    keys = [(0, P.STAND), (18, d), (40, M(d, head=(40.0, 8.0))), (frames, d)]
    return _cel("con_dejected", frames, keys, "conceding", 18, loop=True)


def hands_hips():
    frames = 50
    h = M(P.STAND, head=(20.0, 0.0), spine=(6.0, 0.0, 0.0), armL=ARM_HIPS, armR=ARM_HIPS)
    keys = [(0, P.STAND), (16, h), (frames, M(h, head=(25.0, -10.0)))]
    return _cel("con_hands_hips", frames, keys, "conceding", 16)


def kneel():
    """무릎 꿇기·쪼그려 앉기 (실점 GK·가까운 수비, FR-50·51)."""
    frames = 50
    k = M(P.STAND, hips=(0.0, -0.45, -0.10), legL=(5.0, 95.0, 30.0, 8.0, 0.0), legR=(5.0, 95.0, 30.0, 8.0, 0.0),
          spine=(30.0, 0.0, 0.0), head=(35.0, 0.0), armL=(30.0, 30.0, 40.0), armR=(30.0, 30.0, 40.0))
    keys = [(0, P.STAND), (18, k), (frames, k)]
    return _cel("con_kneel", frames, keys, "conceding", 18, knee=(4, frames))  # 굽히기 시작부터 무릎 지지 — 꿇는 동안 발은 지지가 아니다 (FR-83)


def head_hands():
    frames = 45
    h = M(P.STAND, head=(15.0, 0.0), spine=(-4.0, 0.0, 0.0), armL=ARM_HEAD, armR=ARM_HEAD)
    keys = [(0, P.STAND), (14, h), (frames, M(h, head=(25.0, 0.0)))]
    return _cel("con_head_hands", frames, keys, "conceding", 14)


def encourage_clap():
    """주장 독려: 고개 들고 손뼉을 치며 동료를 다독임 (FR-52)."""
    frames = 40
    a = M(P.STAND, head=(-5.0, 0.0), armL=ARM_CLAP_A, armR=ARM_CLAP_A)
    b = M(a, armL=ARM_CLAP_B, armR=ARM_CLAP_B)
    keys = [(0, M(P.STAND, armL=ARM_SIDE_CAP, armR=ARM_SIDE_CAP)), (8, a), (13, b), (18, a), (23, b), (28, a), (33, b), (frames, a)]
    return _cel("con_encourage_clap", frames, keys, "conceding", 13)


def gk_retrieve():
    """GK 공 꺼내기: 허리를 굽혀 손으로 공을 집음 (058이 공 처리 순간을 기록할 때만 쓴다, FR-50)."""
    frames = 45
    bend = M(P.STAND, hips=(0.0, -0.30, -0.15), spine=(65.0, 0.0, 0.0), head=(20.0, 0.0), armL=ARM_REACH_LOW, armR=ARM_REACH_LOW,
             ikL=(-0.18, 0.10, 0.0, -10.0), ikR=(0.18, -0.10, 0.0, 10.0))
    lift = M(P.STAND, spine=(10.0, 0.0, 0.0), armL=(10.0, 55.0, 80.0), armR=(10.0, 55.0, 80.0))
    keys = [(0, P.STAND), (16, bend), (22, bend), (frames, lift)]
    return _cel("con_gk_retrieve", frames, keys, "conceding", 20, touch=(20, "Hands"))


SCORER = (knee_slide, airplane, jump_fist, roar_fist, arms_wide, finger_sky, chest_beat, point_teammate, small_fist, humble)
TEAM = (hug_receive, hug_give, high_five, clap_walk, gk_fist)
CONCEDING = (dejected, hands_hips, kneel, head_hands, encourage_clap, gk_retrieve)


def clips():
    return [f() for f in SCORER + TEAM + CONCEDING]
