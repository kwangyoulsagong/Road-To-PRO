using System;
using System.Collections.Generic;
using RoadToPro.Core.Logging;
using RoadToPro.Core.Math;
using RoadToPro.MatchEngine.Match.Events;
using RoadToPro.Presentation.Players.Logic.Motion;

namespace RoadToPro.Presentation.Players.Logic
{
    /// <summary>한 엔티티의 한 시각 포즈 지시: 클립·클립 시각·가중치 목록 + 화면 루트 위치·정면 각. 할당 없는 값 타입.</summary>
    public struct PoseSample
    {
        public const int Capacity = 7;
        public int Count;
        int _c0, _c1, _c2, _c3, _c4, _c5, _c6;
        float _t0, _t1, _t2, _t3, _t4, _t5, _t6;
        float _w0, _w1, _w2, _w3, _w4, _w5, _w6;
        /// <summary>화면 루트(바닥) 위치 = 시뮬 위치 + 루트 보정.</summary>
        public Vec3 Root;
        public Vec3 RootOffset;
        public float Yaw;
        /// <summary>자세 오버레이 (054 FR-20~22, 라디안). roll + = 오른쪽, pitch + = 앞.</summary>
        public float Roll, Pitch;
        /// <summary>회피 어깨 돌림 (054 FR-45, 라디안).</summary>
        public float Twist;
        public bool Present;

        public int Clip(int i) => i switch { 0 => _c0, 1 => _c1, 2 => _c2, 3 => _c3, 4 => _c4, 5 => _c5, _ => _c6 };
        public float Time(int i) => i switch { 0 => _t0, 1 => _t1, 2 => _t2, 3 => _t3, 4 => _t4, 5 => _t5, _ => _t6 };
        public float Weight(int i) => i switch { 0 => _w0, 1 => _w1, 2 => _w2, 3 => _w3, 4 => _w4, 5 => _w5, _ => _w6 };

        /// <summary>슬롯을 넘친 가중치(버려진 몫). 0이 아니면 Normalize가 나머지를 키워 합 1을 지킨다.</summary>
        public float Dropped;

        /// <summary>같은 클립은 합친다: 믹서에 클립당 입력이 하나라 따로 두면 앞 항목이 사라진다. 시각은 가중치가 큰 쪽 (054 FR-82).</summary>
        internal void Add(int c, float t, float w)
        {
            if (w <= 1e-5f) return;
            for (int i = 0; i < Count; i++)
            {
                if (Clip(i) != c) continue;
                float old = Weight(i);
                Set(i, c, w > old ? t : Time(i), old + w);
                return;
            }
            if (Count >= Capacity) { Dropped += w; return; }
            Set(Count++, c, t, w);
        }

        void Set(int i, int c, float t, float w)
        {
            switch (i)
            {
                case 0: _c0 = c; _t0 = t; _w0 = w; break;
                case 1: _c1 = c; _t1 = t; _w1 = w; break;
                case 2: _c2 = c; _t2 = t; _w2 = w; break;
                case 3: _c3 = c; _t3 = t; _w3 = w; break;
                case 4: _c4 = c; _t4 = t; _w4 = w; break;
                case 5: _c5 = c; _t5 = t; _w5 = w; break;
                default: _c6 = c; _t6 = t; _w6 = w; break;
            }
        }

        internal void Normalize()
        {
            if (Dropped <= 0 || Count == 0) return;
            float sum = 0;
            for (int i = 0; i < Count; i++) sum += Weight(i);
            float k = 1f / sum;
            _w0 *= k; _w1 *= k; _w2 *= k; _w3 *= k; _w4 *= k; _w5 *= k; _w6 *= k;
        }

        /// <summary>결정론 비교용 해시 (AC-12).</summary>
        public ulong Hash()
        {
            var h = Core.Hashing.StableHasher.Create();
            h.Add(Count);
            for (int i = 0; i < Count; i++) { h.Add(Clip(i)); h.Add(Time(i)); h.Add(Weight(i)); }
            h.Add(Root.X); h.Add(Root.Z); h.Add(Yaw); h.Add(Roll); h.Add(Pitch); h.Add(Twist);
            return h.Value;
        }
    }

    /// <summary>
    /// 화면 루트 보정 (specs/043 FR-46, AC-10). 액션마다 필요한 루트 이동(ActionChoice.RootOffset)을
    /// 접근 구간(시작 − ApproachWindow → 접촉)에 걸쳐 0 → 1로 들이고, 접촉 → 끝 + Release에 걸쳐 1 → 0으로 뺀다(smoothstep).
    /// 합친 보정은 크기 MaxOffset(0.3 m, 054 FR-02 최대)을 넘지 않는다 — 넘는 몫은 버리고 진단 플래그.
    /// </summary>
    public static class RootCorrection
    {
        public const float MaxOffset = 0.3f;
        public const float Release = 0.25f;
        /// <summary>보정이 들어오는 최소 시간(s). 크기 0.3 m면 smoothstep 속도 변화 ≤ 0.5 m/s/프레임 (054 FR-03).</summary>
        public const float MinRamp = 0.25f;

        static float Smooth(float x) => x <= 0 ? 0 : x >= 1 ? 1 : x * x * (3 - 2 * x);

        public static float Ramp(in ActionChoice a, float t) => Ramp(a, t, float.NegativeInfinity);

        /// <summary>from = 같은 선수 앞 액션의 접촉 시각(082 T07b ③): 보정은 그 뒤에서 들어온다 — 다음 동작 보정이 앞 접촉 위치를 끌지 않게.</summary>
        public static float Ramp(in ActionChoice a, float t, float from) => Ramp(a, t, from, float.PositiveInfinity);

        /// <summary>
        /// until = 같은 선수 다음 액션의 접촉 시각(086 T07b): 보정은 그 전에 다 빠진다 — 앞 접촉 보정 꼬리가 다음 접촉 위치를 끌지 않게
        /// (082 T07b ③의 반대쪽. 시드 20261304 트래핑 → 0.16 s 뒤 이긴 슬라이딩에서 6.6 cm).
        /// </summary>
        public static float Ramp(in ActionChoice a, float t, float from, float until)
        {
            float a0 = Math.Min(a.Start - ActionClipSelector.ApproachWindow, a.ContactAt - MinRamp);
            if (from < a.ContactAt && from > a0) a0 = from;
            float a1 = a.End + Release;
            if (until > a.ContactAt && until < a1) a1 = until;
            if (t <= a0 || t >= a1) return 0f;
            if (t < a.ContactAt) return Smooth((t - a0) / Math.Max(1e-4f, a.ContactAt - a0));
            return 1f - Smooth((t - a.ContactAt) / Math.Max(1e-4f, a1 - a.ContactAt));
        }

        public static Vec3 Clamp(Vec3 o) => Clamp(o, MaxOffset);

        /// <summary>082 FR-03 ③: 헤더 액션 동안은 상한이 그 액션의 RootMax(0.6 m).</summary>
        public static Vec3 Clamp(Vec3 o, float max)
        {
            float m = o.Length();
            return m > max ? o * (max / m) : o;
        }
    }

    /// <summary>
    /// 화면 공 보정 상수 (specs/043 FR-44, 054 FR-35, 092 FR-08·09). 보정 자체는 <see cref="BallPullTrack"/>.
    /// </summary>
    public static class BallVisualCorrection
    {
        /// <summary>접촉 앞 끌기 창 (s).</summary>
        public const float BallPullTime = 0.15f;
        /// <summary>092 FR-08 [제안]: 접촉 뒤 보정이 0으로 풀리는 시간 (s) — 끌기 창과 같은 길이.</summary>
        public const float BallReleaseTime = 0.15f;
        /// <summary>054 FR-35 [제안] 15 cm.</summary>
        public const float BallPullMax = 0.15f;

        public static Vec3 Clamp(Vec3 r)
        {
            float m = r.Length();
            return m > BallPullMax ? r * (BallPullMax / m) : r;
        }

        internal static float Smooth(float w)
        {
            w = w < 0f ? 0f : w > 1f ? 1f : w;
            return w * w * (3 - 2 * w);
        }
    }

    /// <summary>092 FR-12 (개정 2): 다른 선수 짧은 간격 연속 접촉의 보정 재배분 규칙.</summary>
    public static class ShortGap
    {
        /// <summary>[제안] 0.05 s.</summary>
        public const float Window = 0.05f;
        /// <summary>[제안] 접촉 루트 상한 25 cm (054 FR-02 일반 이동 최대 30 cm 안).</summary>
        public const float RootMax = 0.25f;
        /// <summary>092 FR-01 [제안]: 화면 공 ≤ 키 속력 × 1.5 또는 + 2 m/s.</summary>
        public const float KJump = 1.5f, VFloor = 2f;

        /// <summary>보정 차 dp를 gap 동안 smoothstep으로 이으면(최고 속력 1.5 · |dp| / gap) FR-01 여유를 넘는가.</summary>
        public static bool Exceeds(Vec3 dp, float gap, float keySpeed)
        {
            float extra = 1.5f * dp.Length() / Math.Max(1e-4f, gap);
            return extra > Math.Max((KJump - 1f) * keySpeed, VFloor);
        }

        /// <summary>루트 보정 전체(수평) → (상한 RootMax 루트, 남는 화면 공 수평 보정).</summary>
        public static (Vec3 root, Vec3 pull) Split(Vec3 rootFull)
        {
            var h = new Vec3(rootFull.X, 0, rootFull.Z);
            float m = h.Length();
            var root = m > RootMax ? h * (RootMax / m) : h;
            return (root, (h - root) * -1f);
        }
    }

    /// <summary>
    /// 092 FR-08·09 (054 FR-35 개정): 화면 공 보정 마디 트랙. 마디 = 화면 공 접촉 시각과 그 접촉의 보정(보정 없는 접촉은 0).
    /// 마디 사이 간격 ≤ 끌기 창 + 풀림 시간이면 앞 보정 → 다음 보정으로 바로 잇고(0으로 돌아가지 않음), 더 길면 앞 마디 뒤 풀림 시간 동안 0으로,
    /// 다음 마디 앞 끌기 창 동안 0 → 보정. 모두 smoothstep이라 마디에서 보정 속도 0 — 접촉 순간 되돌림이 없다(접촉 순간 화면 공 = 키 + 보정).
    /// 재생 시각만의 함수, 조회는 할당 없음. 시뮬 공 위치는 바꾸지 않는다.
    /// </summary>
    public sealed class BallPullTrack
    {
        const float SameTime = 1e-4f;
        readonly float[] _t;
        readonly Vec3[] _p;

        public BallPullTrack(System.Collections.Generic.IList<(float t, Vec3 p)> nodes)
        {
            var list = new System.Collections.Generic.List<(float t, Vec3 p)>(nodes.Count);
            for (int i = 0; i < nodes.Count; i++) list.Add((nodes[i].t, BallVisualCorrection.Clamp(nodes[i].p)));
            list.Sort((a, b) => a.t.CompareTo(b.t));
            var t = new System.Collections.Generic.List<float>();
            var p = new System.Collections.Generic.List<Vec3>();
            foreach (var n in list)
            {
                // 같은 시각 마디(같은 접촉의 여러 선수)는 합한다 — 접촉마다 보정을 더하던 것과 같다
                if (t.Count > 0 && n.t - t[t.Count - 1] <= SameTime) p[p.Count - 1] += n.p;
                else { t.Add(n.t); p.Add(n.p); }
            }
            _t = t.ToArray();
            _p = p.ToArray();
        }

        public int Count => _t.Length;

        public Vec3 Offset(float t)
        {
            int n = _t.Length;
            if (n == 0) return Vec3.Zero;
            // t 이하 마지막 마디 (이분 탐색)
            int lo = 0, hi = n - 1, i = -1;
            while (lo <= hi)
            {
                int mid = (lo + hi) >> 1;
                if (_t[mid] <= t) { i = mid; lo = mid + 1; } else hi = mid - 1;
            }
            const float pull = BallVisualCorrection.BallPullTime, rel = BallVisualCorrection.BallReleaseTime;
            if (i < 0) return _p[0] * BallVisualCorrection.Smooth((t - (_t[0] - pull)) / pull);
            if (i == n - 1) return _p[i] * (1f - BallVisualCorrection.Smooth((t - _t[i]) / rel));
            float t0 = _t[i], t1 = _t[i + 1], gap = t1 - t0;
            if (gap <= pull + rel) return _p[i] + (_p[i + 1] - _p[i]) * BallVisualCorrection.Smooth((t - t0) / gap);
            return _p[i] * (1f - BallVisualCorrection.Smooth((t - t0) / rel)) + _p[i + 1] * BallVisualCorrection.Smooth((t - (t1 - pull)) / pull);
        }
    }

    /// <summary>
    /// 하이라이트 애니메이션 계획 (specs/043 FR-40~62, AC-12). Build가 시뮬 기록에서 엔티티별 로코모션 위상(30 Hz 프레임 경계)과
    /// 액션 목록을 미리 정하고, Evaluate(t)는 재생 시각 t만으로 포즈 지시를 계산한다 — 렌더 fps·배속과 무관.
    /// </summary>
    public sealed partial class AnimPlan
    {
        public const float ActionFadeIn = 0.12f, HitFadeIn = 0.05f, ActionFadeOut = 0.18f;
        /// <summary>이벤트 시각보다 이만큼 이전부터 액션을 준비할 수 있다.</summary>
        public const float Lookahead = 3f;

        readonly ClipLibrary _lib;
        readonly HighlightData _d;
        readonly float[] _speed, _dir, _phase;     // [frame * E + e]
        readonly ActionTimeline[] _tl;
        readonly LocoStyle[] _style;            // 엔티티별 정면 원형 로코모션 (055)
        readonly KickArchetype[] _kick;         // 엔티티별 킥 원형 (055)
        readonly List<(float contactAt, Vec3 pull, long seq)> _ballPulls = new List<(float, Vec3, long)>();
        /// <summary>092 FR-12: 재배분 가능한 보정 (루트로 옮길 수 있는 수평 몫) — 엔티티, 루트 보정 전체(상한 전), 손 IK 여부.</summary>
        readonly List<(long seq, int entity, Vec3 rootFull, bool reach)> _pullSrc = new List<(long, int, Vec3, bool)>();
        /// <summary>080 FR-04·05: 엔티티별 GK 손 IK 키.</summary>
        readonly HandReachTrack[] _reach = NewReach();
        BallPullTrack _pullTrack;
        MotionTrack _track;
        YawTrack _yaw;
        PostureTrack _posture;
        FootPlantPlan _plants;
        readonly TransitionClip[][] _trans = new TransitionClip[HighlightData.Entities][];
        float[] _scale;
        InteractionPlanner _interact;
        FaultFollower _fault;
        ContactKeys _keys;
        int[] _dribble;     // dribble_run_30·50·65 클립
        /// <summary>골대 기둥 (월드 X, Z). 표준 피치 105 m, 골대 폭 7.32 m (044 FR-03·004 GoalFrame과 같은 치수).</summary>
        public static readonly float[] GoalPosts = { -52.5f, -3.66f, -52.5f, 3.66f, 52.5f, -3.66f, 52.5f, 3.66f };
        /// <summary>드리블 런 속도 범위 (플랜 [제안] 2.5~7 m/s).</summary>
        public const float DribbleMin = 2.5f, DribbleMax = 7f;

        public ClipLibrary Library => _lib;
        public HighlightData Data => _d;
        public ActionTimeline Timeline(int e) => _tl[e];
        public MotionTrack Track => _track;
        public ContactKeys Keys => _keys;
        public bool HasSimFault(int e) => _fault.Active(e);
        public FootPlantPlan Plants => _plants;
        public IReadOnlyList<TransitionClip> Transitions(int e) => _trans[e];

        AnimPlan(ClipLibrary lib, HighlightData d)
        {
            _lib = lib;
            _d = d;
            int n = d.Frames * HighlightData.Entities;
            _speed = new float[n];
            _dir = new float[n];
            _phase = new float[n];
            _tl = new ActionTimeline[HighlightData.Entities];
            for (int e = 0; e < _tl.Length; e++) _tl[e] = new ActionTimeline();
            _style = new LocoStyle[HighlightData.Entities];
            _kick = new KickArchetype[HighlightData.Entities];
        }

        public static AnimPlan Build(ClipLibrary lib, AnimationMap map, HighlightData d, ILogger log) => Build(lib, map, d, log, null);

        /// <summary>styles[e] = 엔티티 e의 달리기·킥 원형 (055 FR-51). null이거나 None이면 공유 클립·원형 점수 없음.</summary>
        public static AnimPlan Build(ClipLibrary lib, AnimationMap map, HighlightData d, ILogger log, RunStyleChoice[] styles) =>
            Build(lib, map, d, log, styles, null);

        /// <param name="entityScale">엔티티별 키 배율(기준 1.80 m = 1). null이면 전부 1 (054 FR-87).</param>
        public static AnimPlan Build(ClipLibrary lib, AnimationMap map, HighlightData d, ILogger log, RunStyleChoice[] styles, float[] entityScale)
        {
            var p = new AnimPlan(lib, d);
            p._dribble = new[] { lib.IndexOf("dribble_run_30"), lib.IndexOf("dribble_run_50"), lib.IndexOf("dribble_run_65") };
            if (styles != null)
                for (int e = 0; e < HighlightData.Entities && e < styles.Length; e++)
                {
                    p._style[e] = lib.Style(styles[e]);
                    p._kick[e] = styles[e].Kick;
                }
            p._scale = entityScale;
            p.BuildLocomotion(log);
            var faces = KeeperMotion.FacingOverrides(d);
            faces.AddRange(CelebrationMotion.FacingOverrides(d)); // 060 FR-41: 포옹 상대를 본다
            faces.Sort((a, b) => a.t0 != b.t0 ? a.t0.CompareTo(b.t0) : a.e.CompareTo(b.e));
            p._yaw = new YawTrack(d, faces); // 083 T08a: 이긴 슬라이딩 루트 맞춤이 화면 방향을 쓴다 (데이터만 읽는다 — 순서 무관). 080 T12a: GK 선방은 공이 오는 쪽
            p.BuildActions(map, log);
            p.BuildCelebrations(); // 060: 골 세리머니 (시뮬 계획 → 클립·정점·손)
            foreach (var r in p._reach) r.Finish();
            p.BuildMissedJumps();
            p._keys = new ContactKeys(d);
            p.RebalanceShortGaps();   // 092 FR-12: 다른 선수 짧은 간격 연속 접촉 — 수평 보정을 루트로
            p._pullTrack = p.BuildPullTrack();
            p._track = new MotionTrack(d);
            p._fault = new FaultFollower(d, p._track);
            p._interact = new InteractionPlanner(d, GoalPosts);
            p._posture = new PostureTrack(d, p._track);
            for (int e = 0; e < HighlightData.Entities; e++)
                p._trans[e] = TransitionPlanner.Plan(lib, d, p._track, e, p._tl[e]).ToArray();
            p._plants = new FootPlantPlan(p, d, entityScale);
            return p;
        }

        void BuildLocomotion(ILogger log)
        {
            const int E = HighlightData.Entities;
            float dt = 1f / HighlightData.FrameRate;
            for (int e = 0; e < E; e++)
            {
                float prev = 0f, phase = 0f;
                for (int f = 0; f < _d.Frames; f++)
                {
                    int f0 = Math.Max(0, f - 1), f1 = Math.Min(_d.Frames - 1, f + 1);
                    int i = f * E + e;
                    // 이웃 프레임이 기록 없음이면 현재 프레임으로 대체(교체 투입 순간 속도 폭주 방지)
                    if (!_d.Present[f0 * E + e]) f0 = f;
                    if (!_d.Present[f1 * E + e]) f1 = f;
                    int i0 = f0 * E + e, i1 = f1 * E + e;
                    float span = Math.Max(1, f1 - f0) * dt;
                    float vx = f1 == f0 ? 0f : (_d.X[i1] - _d.X[i0]) / span, vz = f1 == f0 ? 0f : (_d.Z[i1] - _d.Z[i0]) / span;
                    float v = (float)Math.Sqrt(vx * vx + vz * vz);
                    if (!_d.Present[i]) v = 0;
                    if (SwapNear(f, e)) v = 0f; // 081: 교체 투입 순간 — 다른 사람끼리의 위치 차라 속도가 아니다. 기록을 새로 시작 (경고 없음)
                    else v = f == 0 ? v : LocomotionBlend.LimitSpeed(prev, v, dt, log, JumpLabel(f, e));
                    prev = v;
                    float dir = 0f;
                    if (v > 0.05f)
                    {
                        dir = ((float)Math.Atan2(vx, vz) - _d.Yaw[i]) * 180f / (float)Math.PI;
                        dir = ((dir % 360f) + 360f) % 360f;
                    }
                    _speed[i] = v;
                    _dir[i] = dir;
                    _phase[i] = phase;
                    phase += (IsDribbling(f, e, v) ? DribbleRate(v) : LocomotionBlend.PhaseRate(_lib, v, dir, _style[e])) * dt;
                    phase -= (float)Math.Floor(phase);
                }
            }
        }

        bool IsDribbling(int f, int e, float v) => _d.BallOwner[f] == e && v >= DribbleMin && v <= DribbleMax && _dribble[0] >= 0;

        /// <summary>드리블 런 두 클립과 비율 (속도 사이 보간).</summary>
        void DribblePair(float v, out int a, out int b, out float w)
        {
            float v0 = _lib.Get(_dribble[0]).Speed, v1 = _lib.Get(_dribble[1]).Speed, v2 = _lib.Get(_dribble[2]).Speed;
            if (v <= v1)
            {
                a = _dribble[0];
                b = _dribble[1];
                w = v <= v0 ? 0f : (v - v0) / (v1 - v0);
            }
            else
            {
                a = _dribble[1];
                b = _dribble[2];
                w = v >= v2 ? 1f : (v - v1) / (v2 - v1);
            }
        }

        float DribbleRate(float v)
        {
            DribblePair(v, out var a, out var b, out var w);
            var ca = _lib.Get(a);
            var cb = _lib.Get(b);
            float stride = ca.Speed * ca.Length + (cb.Speed * cb.Length - ca.Speed * ca.Length) * w;
            return stride > 0f ? v / stride : 0f;
        }

        float ScaleOf(int e) => _scale != null && e < _scale.Length && _scale[e] > 0f ? _scale[e] : 1f;

        int EntityFor(in AnimEvent ev, MapWho who)
        {
            switch (who)
            {
                case MapWho.Other: return ev.Other;
                case MapWho.Referee: return HighlightData.Players;
                default: return ev.Entity;
            }
        }

        readonly List<int> _gateBuf = new List<int>();
        readonly List<int> _headerBuf = new List<int>(1);
        /// <summary>070 FR-11 빗나간 슬라이딩 다운 시간(s) = Data/tuning/action.json act.tackle.slideDown (082 FR-04, 테스트가 같음을 확인).</summary>
        public const float SlideDown = 1.2f;
        /// <summary>tackle_slide_r 누운 자세의 마지막 클립 시각(s): 접촉(0.4 s) ~ 0.8 s 골반 0.39 m 평탄, 0.8 s부터 일어남 (082 T09 측정).</summary>
        public const float SlideHoldClipTime = 0.8f;

        /// <summary>태클 동작 허용 거리 (058 FR-50, highlight.tackleMaxDistance).</summary>
        public const float TackleMaxDistance = TackleGate.DefaultMaxDistance;

        readonly List<int> _styleBuf = new List<int>();

        /// <summary>specs/070: 슬라이딩 태클이면 id에 "slide"가 든 클립만, 아니면 그 클립을 뺀다. 남는 후보가 없으면 원래 후보.</summary>
        IReadOnlyList<int> TackleStyle(IReadOnlyList<int> cands, bool sliding)
        {
            _styleBuf.Clear();
            for (int i = 0; i < cands.Count; i++)
            {
                var id = _lib.Get(cands[i]).Id;
                var slide = id != null && id.IndexOf("slide", StringComparison.Ordinal) >= 0;
                if (slide == sliding) _styleBuf.Add(cands[i]);
            }
            return _styleBuf.Count > 0 ? _styleBuf : cands;
        }

        static HandReachTrack[] NewReach()
        {
            var r = new HandReachTrack[HighlightData.Entities];
            for (int i = 0; i < r.Length; i++) r[i] = new HandReachTrack();
            return r;
        }

        /// <summary>080 FR-04: 시각 t의 GK 손 IK 이동량(월드, 가중치 곱함)·손(1 왼 · 2 오른). 런타임 HandReachIk가 쓴다.</summary>
        public void HandReachAt(int e, float t, out Vec3 reach, out int hands, out float weight)
        {
            _reach[e].Sample(t, out reach, out hands, out weight);
            if (hands == 0) _hold[e].Sample(t, out reach, out hands, out weight); // 060 포옹 손 유지 (GK 손 키가 없을 때)
        }

        /// <summary>화면 방향 (YawTrack, 라디안) — 테스트·진단.</summary>
        public float ScreenYaw(int e, float t) => _yaw.At(e, t);

        /// <summary>080: 엔티티의 손 IK 키 (테스트·진단).</summary>
        public HandReachTrack ReachTrack(int e) => _reach[e];

        static Vec3 RotY(Vec3 v, float yaw)
        {
            float sy = (float)Math.Sin(yaw), cy = (float)Math.Cos(yaw);
            return new Vec3(v.X * cy + v.Z * sy, v.Y, -v.X * sy + v.Z * cy);
        }

        void AddMissReach(in AnimEvent ev, int e, in ActionChoice choice, float yaw, float contact)
        {
            var c = _lib.Get(choice.Clip);
            if (!KeeperMotion.UsesReach(c)) return;
            float sc = ScaleOf(e);
            var cw = _d.Pos(e, contact) + RotY(c.ContactPoint * sc, yaw);
            _reach[e].Add(choice.ContactAt, KeeperMotion.MissReach(cw, ev.BallPos, KeeperMotion.Decode(ev).Fingertip), KeeperMotion.HandsOf(c.Rule));
        }

        void BuildActions(AnimationMap map, ILogger log)
        {
            var evs = new List<AnimEvent>(_d.Events);
            evs.Sort((a, b) => a.Time != b.Time ? a.Time.CompareTo(b.Time) : a.Seq.CompareTo(b.Seq));
            foreach (var ev in evs)
            {
                if (map.IsNone(ev.Kind)) continue;
                if (KeeperMotion.SupersededSmother(_d.Events, ev)) continue; // 080 T13a: 같은 순간 손 받기가 스마더 동작을 맡는다
                var cands = map.Has(ev.Kind) ? map.Candidates(ev.Kind, ev.Outcome) : map.Resolve(ev.Kind, log);
                cands = KeeperMotion.Candidates(map, _d.Events, ev, cands); // 080 FR-03·06: GK 동작 종류·높이 구간, 손 배급 방식
                if (cands.Count == 0) continue;
                var who = map.Who(ev.Kind);
                int e = EntityFor(ev, who);
                if (e < 0 || e >= HighlightData.Entities) continue;
                bool simSlide = ev.Kind == SimEventKind.Tackle && (ev.Flags & AnimEvent.FromSim) != 0 && (ev.Flags & EventCodes.TackleSliding) != 0;
                // 070: 슬라이딩 비트 → 슬라이딩 클립 (합성 장면은 그대로). 082 T03 원인 ④: 결과별 후보(win = 서서 tackle_win_r)보다 비트가 먼저
                if (ev.Kind == SimEventKind.Tackle && (ev.Flags & AnimEvent.FromSim) != 0) cands = TackleStyle(simSlide ? map.Candidates(ev.Kind) : cands, simSlide);
                if (TackleGate.Applies(ev.Kind) && !simSlide) // 058 FR-50·51: 상대가 가까울 때만 태클 동작 (082 원인 ①: 실경기 슬라이딩은 시뮬이 판정 거리를 이미 확인 — 제외)
                {
                    TackleGate.Filter(_lib, cands, _d, ev, e, TackleMaxDistance, _gateBuf, log);
                    if (_gateBuf.Count == 0) continue;
                    cands = _gateBuf;
                }
                bool header = HeaderMotion.IsHeader(ev) && !MissesBall(ev);
                if (header) // 082 FR-01: 필요한 점프로 점프/서서 헤딩을 고른다. 083 T02d: 043 맵 Pass·Cross 후보에는 헤딩 클립이 없어(발 패스가 고르면 안 됨) 후보와 상관없이 쓴다
                {
                    int hc = HeaderMotion.Choose(_lib, ev.BallPos.Y, ScaleOf(e));
                    if (hc >= 0) { _headerBuf.Clear(); _headerBuf.Add(hc); cands = _headerBuf; }
                }
                bool hit = ev.Kind == SimEventKind.Foul || ev.Kind == SimEventKind.Injury;
                float t = ev.Time; // 060: 골 세리머니는 BuildCelebrations (매핑 표 Goal = none)
                if (t > _d.EndTime) continue;
                var tl = _tl[e];
                ActionChoice choice;
                if (hit)
                {
                    var victim = _d.Pos(e, t);
                    int attacker = ev.Entity == e ? ev.Other : ev.Entity;
                    var push = attacker >= 0 && attacker != e ? victim - _d.Pos(attacker, t) : new Vec3(0, 0, 1);
                    int clip = HitDirection.FallClip(_lib, push, _d.YawAt(e, t));
                    var c = _lib.Get(clip);
                    choice = new ActionChoice(clip, t, 1f, t, t + c.Length, 1f, Vec3.Zero, false);
                }
                else
                {
                    float now = tl.EarliestStart(Math.Max(_d.StartTime, ev.Time - Lookahead), false);
                    now = Math.Max(now, tl.LastContactBefore(t));   // 앞 접촉이 끝나기 전에 시작하지 않는다 (043 FR-60, 054 FR-82)
                    float contact = Math.Max(t, now);
                    // 083 T08a: 이긴 슬라이딩은 접촉점이 루트 앞 1 m 이상이라 시뮬 방향 ↔ 화면 방향(YawTrack 평활) 몇 도 차가 발–공 ~10 cm가 된다 — 화면 방향으로 맞춘다
                    float yawQ = (simSlide && ev.Outcome == ActionOutcome.Win) || KeeperMotion.IsSave(ev) || ev.Part == BodyPart.Hand ? _yaw.At(e, contact) : _d.YawAt(e, contact); // 080 T12a·T13a: GK 선방·손 동작도 화면 방향 (선방 방향 보정 구간이 뒤 동작까지 걸친다)
                    var q = new ActionRequest(now, contact, _d.Pos(e, contact), yawQ, ev.BallPos, ev.BallVelOut,
                        SpeedAt(e, contact - 0.3f), ev.Part, _kick[e], ScaleOf(e));
                    choice = ActionClipSelector.Select(_lib, cands, q);
                    if (MissesBall(ev))
                    {
                        choice = choice.WithRootOffset(Vec3.Zero);    // 닿지 않는 동작: 공에 맞추지 않는다 (054 FR-36·44·83)
                        AddMissReach(ev, e, choice, yawQ, contact);   // 080 FR-05: 실점 다이빙 손은 공을 비켜 가거나(≥ 15 cm) 손끝(≤ 10 cm)
                    }
                    else if (_lib.Get(choice.Clip).HasContact)
                    {
                        // 접촉 순간 루트 오차 ≤ 10 cm (054 FR-02). 남는 차이는 화면 공 보정(≤ 15 cm, FR-35)이 맡는다
                        var offset = choice.RootOffset;
                        float m = offset.Length();
                        bool hd = header && _lib.Get(choice.Clip).ContactPart == BodyPart.Head;
                        bool slideWin = simSlide && ev.Outcome == ActionOutcome.Win; // 083 FR-03 ⓑ
                        float cap = hd ? HeaderMotion.RootCap(_lib.Get(choice.Clip).ContactPoint, ScaleOf(e)) // 082 FR-03 ③: 헤더는 headRadius + 이마 앞 거리까지
                                  : slideWin ? SlideMotion.RootCap(_lib.Get(choice.Clip).ContactPoint, ScaleOf(e)) // 083: 이긴 슬라이딩은 도달 거리 + 클립 접촉점까지
                                  : MotionDefaults.RootContactMax;
                        var clamped = m > cap ? offset * (cap / m) : offset;
                        var residual = offset - clamped;
                        float clipY = _lib.Get(choice.Clip).ContactPoint.Y * ScaleOf(e);
                        float lift = 0f; // 082 FR-03 ②
                        if (hd)
                        {
                            int st = _lib.IndexOf(HeaderMotion.StandClip);
                            bool jump = _lib.Get(choice.Clip).Id == HeaderMotion.JumpClip && st >= 0;
                            lift = jump ? HeaderMotion.JumpLift(ev.BallPos.Y, _lib.Get(choice.Clip).ContactPoint.Y, _lib.Get(st).ContactPoint.Y, ScaleOf(e))
                                        : HeaderMotion.Lift(ev.BallPos.Y, _lib.Get(choice.Clip).ContactPoint.Y, ScaleOf(e));
                        }
                        // 남는 높이 차는 화면 공이 맡는다 (헤더는 리프트 뒤 차이)
                        var pull = residual * -1f + new Vec3(0, clipY + lift - ev.BallPos.Y, 0);
                        var cc = _lib.Get(choice.Clip);
                        if (KeeperMotion.UsesReach(cc))
                        {
                            // 080 FR-04: 루트(≤ 10 cm) 뒤 남는 차를 손 IK(≤ 30 cm)가 먼저 맡고, 그래도 남는 차만 화면 공 보정(054 FR-35)
                            float sc = ScaleOf(e);
                            var cw = ev.BallPos + pull;
                            var reach = KeeperMotion.HandReach(pull * -1f, cw, cw + RotY((cc.ShoulderL - cc.ContactPoint) * sc, yawQ),
                                cw + RotY((cc.ShoulderR - cc.ContactPoint) * sc, yawQ), cc.ArmLength, sc);
                            _reach[e].Add(choice.ContactAt, reach, KeeperMotion.HandsOf(cc.Rule));
                            pull += reach;
                        }
                        if (pull.LengthSq() > 1e-8f)
                        {
                            _ballPulls.Add((choice.ContactAt, pull, ev.Seq));
                            _pullSrc.Add((ev.Seq, e, offset, KeeperMotion.UsesReach(cc) || hd || slideWin));
                        }
                        choice = choice.WithRootOffset(clamped);
                        if (hd || slideWin) choice = choice.WithRootCap(lift, cap);
                    }
                    // 082 FR-04: 빗나간 슬라이딩은 070 다운(act.tackle.slideDown)이 끝날 때까지 누운 자세(클립 시각 SlideHoldClipTime)로 멈췄다가 일어난다
                    if (simSlide && ev.Outcome == ActionOutcome.Fail)
                    {
                        float tHold = choice.Start + SlideHoldClipTime / choice.Rate;
                        float hold = choice.ContactAt + SlideDown - tHold;
                        if (hold > 0f) choice = choice.WithHold(SlideHoldClipTime, hold);
                    }
                    tl.EndBefore(choice.Start, choice.ContactAt);
                }
                tl.Add(choice, hit, ev.Seq);
                if (ev.Kind == SimEventKind.Clearance && ev.Part == BodyPart.Head && ev.Other >= 0 && ev.Other < HighlightData.Entities)
                    AddHeaderLoser(ev, map);
            }
        }

        /// <summary>
        /// 시뮬 판정이 공에 닿지 않음인가 (054 FR-36·44·83). 실패한 태클·선방·경합은 닿지 않지만,
        /// 실패한 트래핑·빗맞은 슈팅·패스는 공에 닿은 뒤 결과가 나쁜 것이라 접촉한다.
        /// </summary>
        public static bool MissesBall(in AnimEvent ev)
        {
            if (ev.Outcome != ActionOutcome.Fail) return false;
            switch (ev.Kind)
            {
                case SimEventKind.Tackle:
                case SimEventKind.Save:
                case SimEventKind.Catch:
                case SimEventKind.Punch:
                case SimEventKind.Parry:
                case SimEventKind.DiveStart: // 011: 접촉 없는 다이빙(실점)
                case SimEventKind.Block:
                case SimEventKind.Interception:
                case SimEventKind.Clearance:
                case SimEventKind.Duel:
                    return true;
                default:
                    return false;
            }
        }

        readonly List<(long seq, int entity, string reason)> _jumpSkips = new List<(long, int, string)>();
        readonly List<(long seq, int entity, float pass)> _jumpPass = new List<(long, int, float)>();

        /// <summary>
        /// 083 FR-01·02: 놓친 공중볼 경합 점프. 이벤트 동작을 다 만든 뒤 넣는다 — Missed 이벤트는 정점보다 늦게 오므로,
        /// 그사이 같은 선수의 수신 등 동작이 이미 타임라인에 있어야 겹침(FR-02)을 판정할 수 있다.
        /// </summary>
        void BuildMissedJumps()
        {
            foreach (var j in _d.AerialJumps)
            {
                if (j.Entity < 0 || j.Entity >= HighlightData.Players) continue;
                if (j.Skip != null) { _jumpSkips.Add((j.Seq, j.Entity, j.Skip)); continue; }
                int e = j.Entity;
                // 085 FR-01: 정점 = 공이 이 선수 점프 머리 높이 + 여유를 내려오며 지나는 순간 (기록 정점 ± Window 안). 없으면 사유(FR-02)
                float target = MissedJumpMotion.TargetHeadY(_lib, j.JumpHeight, ScaleOf(e));
                if (float.IsNaN(target)) { _jumpSkips.Add((j.Seq, e, MissedJumpMotion.ReasonNoClip)); continue; }
                if (!MissedJumpMotion.FindPassTime(_d, target, j.ApexAt, MissedJumpMotion.Window, out var pass, out var why)) { _jumpSkips.Add((j.Seq, e, why)); continue; }
                var jp = j.WithApex(pass);
                float t = pass;
                _d.FrameAt(t, out var f, out var a);
                var ball = _d.Ball[f] + (_d.Ball[Math.Min(f + 1, _d.Frames - 1)] - _d.Ball[f]) * a;
                if (MissedJumpMotion.Plan(_lib, _tl[e], jp, ScaleOf(e), _d.StartTime, _d.EndTime, _d.Pos(e, t), _d.YawAt(e, t), ball, out var choice, out var reason))
                {
                    _tl[e].Add(choice, false, MissedJumpMotion.SeqOf(j.Seq));
                    _jumpPass.Add((j.Seq, e, pass));
                }
                else _jumpSkips.Add((j.Seq, e, reason));
            }
        }

        /// <summary>085 진단: 놓친 경합 참여자의 정점(공 통과 시각, 재생 초). 점프를 넣지 않았으면 NaN.</summary>
        public float MissedJumpPassTime(long headerSeq, int entity)
        {
            foreach (var s in _jumpPass) if (s.seq == headerSeq && s.entity == entity) return s.pass;
            return float.NaN;
        }

        /// <summary>083 진단: 놓친 경합(Header 이벤트 번호) 참여자에게 점프를 넣지 않은 사유. 넣었거나 대상이 아니면 null.</summary>
        public string MissedJumpSkipReason(long headerSeq, int entity)
        {
            foreach (var s in _jumpSkips) if (s.seq == headerSeq && s.entity == entity) return s.reason;
            return null;
        }

        /// <summary>헤딩 경합 패자 (054 FR-43): 같이 뛰지만 정점이 늦어 공에 닿지 않는다. 지연 [제안] 0.07 s.</summary>
        const float LoserDelay = 0.07f;

        void AddHeaderLoser(in AnimEvent ev, AnimationMap map)
        {
            int clip = _lib.IndexOf("header_jump");
            if (clip < 0) return;
            var c = _lib.Get(clip);
            float contact = ev.Time + LoserDelay;
            float start = Math.Max(_d.StartTime, contact - c.ContactTime);
            float rate = contact > start ? c.ContactTime / (contact - start) : 1f;
            _tl[ev.Other].Add(new ActionChoice(clip, start, rate, contact, start + c.Length / rate, 1f, Vec3.Zero, false), false, ev.Seq);
        }

        public float SpeedAt(int e, float t)
        {
            _d.FrameAt(t, out var f, out var a);
            int i0 = f * HighlightData.Entities + e, i1 = i0 + HighlightData.Entities;
            return _speed[i0] + (_speed[i1] - _speed[i0]) * a;
        }

        static float Smooth(float x) => x <= 0 ? 0 : x >= 1 ? 1 : x * x * (3 - 2 * x);

        float ActionWeight(in ActionChoice a, bool hit, float t)
        {
            if (t < a.Start || t >= a.End) return 0f;
            float fin = hit ? HitFadeIn : ActionFadeIn;
            // 086 T07a: 장면 첫 순간에 시작하는 동작은 섞어 들어올 앞 포즈가 없다 — 처음부터 온전히 (전에는 접촉이 장면 시작 0.05 s 뒤인
            // 이긴 슬라이딩이 페이드인 중이라 가중치 ≈ 0.5 → 발–공 63 cm, 시드 20261317)
            if (a.Start <= _d.StartTime + 1e-4f) fin = 1e-4f;
            // 접촉이 끝나기 전에 빠지지 않는다: 다음 접촉이 바로 오면(FR-82) 접촉 뒤 남은 시간 안에 빠진다
            float fout = hit ? ActionFadeOut : Math.Min(ActionFadeOut, Math.Max(1e-3f, a.End - a.ContactAt));
            return Smooth((t - a.Start) / fin) * Smooth((a.End - t) / fout);
        }

        /// <summary>재생 시각 t(시뮬 초)의 엔티티 e 포즈 지시. 같은 t → 같은 결과 (AC-12).</summary>
        public void Evaluate(int e, float t, ref PoseSample s)
        {
            EvaluateBase(e, t, ref s);
        }

        /// <summary>
        /// 060: 반복 세리머니 클립 시각. 달리며 하는 동작(055 보법 내장)은 로코모션 걸음 위상에 맞추고(FR-83 발 디딤),
        /// 제자리 반복(실망 등)은 시간으로 돌린다.
        /// </summary>
        float CelebrationLoopTime(int e, float t, in ActionChoice ac, ClipInfo c, int f, float a)
        {
            if (c.CelRunning)
            {
                const int E = HighlightData.Entities;
                int i0 = f * E + e, i1 = Math.Min(i0 + E, _phase.Length - 1);
                float ph0 = _phase[i0], ph1 = _phase[i1];
                float dp = ph1 - ph0;
                if (dp < 0) dp += 1f;
                float ph = ph0 + dp * a;
                return (ph - (float)Math.Floor(ph)) * c.Length;
            }
            float raw = (t - ac.Start) * ac.Rate;
            if (raw <= 0f) return 0f;
            return raw - c.Length * (float)Math.Floor(raw / c.Length);
        }

        /// <summary>시뮬 공 + 접촉 키 (054 FR-52).</summary>
        public Vec3 BallKeyed(float t) => _keys.Ball(t);

        /// <summary>전환·액션·로코모션 합성 + 루트·방향·자세. 발 디딤 계획의 입력이기도 하다.</summary>
        internal void EvaluateBase(int e, float t, ref PoseSample s)
        {
            s = default;
            const int E = HighlightData.Entities;
            _d.FrameAt(t, out var f, out var a);
            int i0 = f * E + e, i1 = i0 + E;
            s.Present = a < 0.5f ? _d.Present[i0] : _d.Present[i1];
            var simPos = _d.Pos(e, t);
            s.Yaw = _yaw.At(e, t);
            // 액션 (최대 2개: 이전 액션이 끝나며 빠지는 중일 수 있다)
            var tl = _tl[e];
            float actW = 0f;
            Vec3 off = Vec3.Zero;
            float lift = 0f, rootMax = RootCorrection.MaxOffset;
            float prevContact = float.NegativeInfinity;
            for (int k = 0; k < tl.Count; k++)
            {
                var ac = tl.Get(k);
                float nextContact = float.PositiveInfinity; // 086 T07b: 이 액션 뒤 첫 접촉 (히트 제외)
                for (int k2 = 0; k2 < tl.Count; k2++)
                {
                    if (k2 == k || tl.IsHit(k2)) continue;
                    float c2 = tl.Get(k2).ContactAt;
                    if (c2 > ac.ContactAt && c2 < nextContact) nextContact = c2;
                }
                float ramp = RootCorrection.Ramp(ac, t, prevContact, nextContact);
                if (ac.ContactAt > prevContact) prevContact = ac.ContactAt;
                off += ac.RootOffset * ramp;
                if (ac.Lift != 0f) lift += ac.Lift * HeaderMotion.LiftWeight(ac.Start, ac.ContactAt, t); // 082 FR-03 ②
                if (ramp > 0f && ac.RootMax > rootMax) rootMax = ac.RootMax;
                float w = ActionWeight(ac, tl.IsHit(k), t);
                if (w <= 0) continue;
                w = Math.Min(w, 1f - actW);
                var c = _lib.Get(ac.Clip);
                float ct = c.IsCelebration && c.Loop ? CelebrationLoopTime(e, t, ac, c, f, a) : ac.ClipTime(t, c.Length);
                s.Add(ac.Clip, ct, w);
                actW += w;
            }
            _interact.At(e, t, out var ix, out var iz, out var twist);
            off += new Vec3(ix, 0, iz);
            s.RootOffset = RootCorrection.Clamp(off, rootMax) + new Vec3(0, lift, 0);
            s.Twist = twist * (1f - actW);
            if (_fault.Active(e))
            {
                _fault.At(e, t, out var fx, out var fz);
                s.RootOffset += new Vec3(fx, 0, fz);
            }
            s.Root = simPos + s.RootOffset;
            // 전환 동작 (액션이 쓰고 남은 몫)
            var trans = _trans[e];
            float transW = 0f;
            for (int k = 0; k < trans.Length; k++)
            {
                ref readonly var tc = ref trans[k];
                if (t < tc.Start) break;
                if (t >= tc.End) continue;
                float w = Smooth((t - tc.Start) / TransitionPlanner.FadeIn) * Smooth((tc.End - t) / TransitionPlanner.FadeOut);
                w = Math.Min(w, 1f - actW - transW);
                if (w <= 0f) continue;
                var c = _lib.Get(tc.Clip);
                s.Add(tc.Clip, Math.Min(c.Length, (t - tc.Start) * tc.Rate), w);
                transW += w;
            }
            // 자세 오버레이: 액션 중에는 줄이고, 자세를 이미 가진 전환 클립 동안 숙임·젖힘은 뺀다
            _posture.At(e, t, out var roll, out var pitch);
            s.Roll = roll * (1f - actW);
            s.Pitch = pitch * (1f - actW - transW);
            // 로코모션 (나머지 가중치)
            float locoW = 1f - actW - transW;
            if (locoW > 1e-5f)
            {
                float v = _speed[i0] + (_speed[i1] - _speed[i0]) * a;
                float d0 = _dir[i0], d1 = _dir[i1];
                float dd = (float)Math.IEEERemainder(d1 - d0, 360.0);
                float dir = d0 + dd * a;
                dir -= 360f * (float)Math.Floor(dir / 360f); // 0°/359.99° 사이 보간이 음수가 되면 엉뚱한 방향 클립을 고른다 (056 T14a)
                float ph0 = _phase[i0], ph1 = _phase[i1];
                float dp = ph1 - ph0;
                if (dp < 0) dp += 1f;
                float ph = ph0 + dp * a;
                if (IsDribbling(a < 0.5f ? f : f + 1, e, v) && Math.Abs(((dir + 180f) % 360f) - 180f) < 30f)
                {
                    DribblePair(v, out var da, out var db, out var dw);
                    s.Add(da, ph * _lib.Get(da).Length, (1f - dw) * locoW);
                    s.Add(db, ph * _lib.Get(db).Length, dw * locoW);
                }
                else
                {
                    var ls = LocomotionBlend.Evaluate(_lib, v, dir, ph, t, _style[e]);
                    for (int i = 0; i < ls.Count; i++) s.Add(ls.Clip(i), ls.Time(i), ls.Weight(i) * locoW);
                }
            }
            s.Normalize();
        }

        /// <summary>화면 공 위치 = 시뮬 공(접촉 키) + 보정 마디 트랙 (043 FR-44, 054 FR-35, 092 FR-08·09).</summary>
        public Vec3 BallVisual(float t) => _keys.Ball(t) + _pullTrack.Offset(t);

        /// <summary>
        /// 092 FR-08·09: 보정 마디 = 보정이 있는 접촉(클립 접촉 시각) + 보정 없는 화면 공 접촉 키(0, 그 접촉 순간 화면 공 = 키 — 082 T07b와 같은 목적).
        /// </summary>
        /// <summary>
        /// 092 FR-12 (개정 2·4): 화면 공 접촉 두 개(개정 4부터 같은 선수 포함)가 <see cref="ShortGap.Window"/> 안에 이어지고 두 보정 차이로 그 사이 화면 공이
        /// FR-01 여유를 넘으면, 두 접촉의 수평 보정을 그 선수 액션의 루트 보정으로 옮긴다(접촉 루트 상한 <see cref="ShortGap.RootMax"/>).
        /// 손 IK(GK)·헤더·이긴 슬라이딩은 자기 상한 규칙이 있어 옮기지 않는다. 시각·Seq 순 고정 순회(결정론).
        /// </summary>
        void RebalanceShortGaps()
        {
            if (_ballPulls.Count == 0) return;
            var pullAt = new Dictionary<long, int>();
            for (int i = 0; i < _ballPulls.Count; i++) pullAt[_ballPulls[i].seq] = i;
            var src = new Dictionary<long, int>();
            for (int i = 0; i < _pullSrc.Count; i++) src[_pullSrc[i].seq] = i;
            // 마디 = 화면 공 접촉 (시각, 엔티티, seq, 보정)
            var nodes = new List<(float t, int e, long seq)>();
            foreach (var ev in _d.Events)
                if (ContactKeys.IsBallTouch(ev.Kind) && !MissesBall(ev))
                    nodes.Add((pullAt.TryGetValue(ev.Seq, out var pi) ? _ballPulls[pi].contactAt : ev.Time, ev.Entity, ev.Seq));
            nodes.Sort((a, b) => a.t != b.t ? a.t.CompareTo(b.t) : a.seq.CompareTo(b.seq));
            var moved = new HashSet<long>();
            for (int i = 0; i + 1 < nodes.Count; i++)
            {
                var a = nodes[i];
                var b = nodes[i + 1];
                float gap = b.t - a.t;
                if (gap > ShortGap.Window + 1e-3f || gap <= 0f) continue; // 092 개정 4: 같은 선수 연속 접촉도. 창 경계 포함(정확히 50 ms 간격이 float 오차로 빠지던 것)
                Vec3 pa = pullAt.TryGetValue(a.seq, out var ia) ? _ballPulls[ia].pull : Vec3.Zero;
                Vec3 pb = pullAt.TryGetValue(b.seq, out var ib) ? _ballPulls[ib].pull : Vec3.Zero;
                float keySpeed = (_keys.Ball(b.t) - _keys.Ball(a.t)).Length() / gap;
                if (!ShortGap.Exceeds(pb - pa, gap, keySpeed)) continue;
                foreach (var n in new[] { a, b })
                {
                    if (moved.Contains(n.seq) || !pullAt.TryGetValue(n.seq, out var pi) || !src.TryGetValue(n.seq, out var si)) continue;
                    var s = _pullSrc[si];
                    if (s.reach || !_tl[s.entity].TryGet(n.seq, out var ch)) continue;
                    var (root, pullH) = ShortGap.Split(s.rootFull);
                    var old = _ballPulls[pi];
                    var vert = new Vec3(0, old.pull.Y, 0);
                    _ballPulls[pi] = (old.contactAt, pullH + vert, old.seq);
                    _tl[s.entity].Replace(n.seq, ch.WithRootOffset(root)); // 전체 루트 상한(RootCorrection.MaxOffset 0.3 m)은 그대로 — 25 cm는 그 안
                    moved.Add(n.seq);
                }
            }
        }

        BallPullTrack BuildPullTrack()
        {
            var nodes = new List<(float t, Vec3 p)>(_ballPulls.Count + 16);
            var pulled = new HashSet<long>();
            foreach (var bp in _ballPulls) { nodes.Add((bp.contactAt, bp.pull)); pulled.Add(bp.seq); }
            foreach (var ev in _d.Events)
                if (ContactKeys.IsBallTouch(ev.Kind) && !MissesBall(ev) && !pulled.Contains(ev.Seq)) nodes.Add((ev.Time, Vec3.Zero));
            return new BallPullTrack(nodes);
        }

        /// <summary>속도 점프 원인 표시 (058 FR-12). 배치·기록 원인은 경기 시각·엔티티를 덧붙인다 (081: 원인 추적용, 판단 원인 무시 규칙과 겹치지 않게 끝에만).</summary>
        string JumpLabel(int f, int e)
        {
            var c = Highlight.Logic.JumpClassifier.Classify(_d, f, e);
            var label = Highlight.Logic.JumpClassifier.Label(c);
            if (c == JumpCause.Decision) return label;
            return label + " (t=" + (_d.StartTime + f / (double)HighlightData.FrameRate).ToString("0.00", System.Globalization.CultureInfo.InvariantCulture) + " s, e=" + e + ")";
        }

        bool SwapNear(int f, int e)
        {
            const int E = HighlightData.Entities;
            for (int k = f; k <= f + 1; k++) if (k > 0 && k < _d.Frames && _d.Swap[k * E + e]) return true;
            return false;
        }
    }
}
