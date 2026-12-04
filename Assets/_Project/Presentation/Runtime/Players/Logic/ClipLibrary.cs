using System;
using System.Collections.Generic;
using System.Globalization;
using RoadToPro.Core.Math;
using RoadToPro.Core.Serialization;
using RoadToPro.MatchEngine.Match.Events;

namespace RoadToPro.Presentation.Players.Logic
{
    public enum Gait : byte
    {
        Idle = 0,
        Walk = 1,
        Jog = 2,
        Run = 3,
        Sprint = 4,
    }

    /// <summary>
    /// 접촉점 규칙 (specs/043 FR-32, Art/Blender/scripts/player/clips/base.py와 같은 정의).
    /// 점 = lerp(본 머리, toward 머리, T) + 위·Up + 정면·Fwd + 오른쪽·Side. 정면은 BasisFoot이면 bone→toward 수평 방향, 아니면 골반 정면.
    /// 계산 결과는 접촉 순간 공 중심이 있어야 할 위치다.
    /// </summary>
    public readonly struct ContactRule
    {
        public readonly string Bone, Toward;
        public readonly float T, Up, Fwd, Side;
        public readonly bool BasisFoot;

        public ContactRule(string bone, string toward, float t, float up, float fwd, float side, bool basisFoot)
        {
            Bone = bone;
            Toward = toward;
            T = t;
            Up = up;
            Fwd = fwd;
            Side = side;
            BasisFoot = basisFoot;
        }

        /// <summary>본 머리 위치로 접촉점 계산. hipL·hipR = LeftUpperLeg·RightUpperLeg 머리(골반 정면 계산용).</summary>
        public Vec3 Evaluate(Vec3 bone, Vec3 toward, Vec3 hipL, Vec3 hipR, float scale = 1f)
        {
            var p = bone + (toward - bone) * T;
            Vec3 f;
            var d = toward - bone;
            var dh = new Vec3(d.X, 0, d.Z);
            if (BasisFoot && Toward != null && dh.LengthSq() > 1e-12f) f = dh.Normalized();
            else
            {
                var r = hipR - hipL;
                f = new Vec3(-r.Z, 0, r.X).Normalized(); // cross(r, up)
            }
            var side = new Vec3(f.Z, 0, -f.X);            // cross(up, f) = 오른쪽
            return p + new Vec3(0, Up * scale, 0) + f * (Fwd * scale) + side * (Side * scale);
        }
    }

    /// <summary>한 발의 접지 구간 (specs/054 발 고정). 프레임(30 fps), 발끝(Toes) 선수 좌표 X·Z. 루프 클립은 F1 > Frames로 감길 수 있다.</summary>
    public readonly struct StanceSpan
    {
        public readonly float F0, F1, X0, Z0, X1, Z1;

        public StanceSpan(float f0, float f1, float x0, float z0, float x1, float z1)
        {
            F0 = f0;
            F1 = f1;
            X0 = x0;
            Z0 = z0;
            X1 = x1;
            Z1 = z1;
        }
    }

    /// <summary>클립 하나의 태그 (player.clips.json).</summary>
    public sealed class ClipInfo
    {
        public const float Fps = 30f;

        public string Id, Group, Gait, Outcome, Kind;
        /// <summary>055 달리기 원형("r1"…"r8", "gk")과 흔들기 극단("lo"·"hi"). 공유 클립은 null.</summary>
        public string Style, Variant;
        /// <summary>055 킥 원형 (FR-61). 원형 없는 킥은 None.</summary>
        public KickArchetype KickStyle;
        /// <summary>055 출발·감속 클립의 걸음별 평균 속도(m/s). 없으면 null.</summary>
        public float[] SpeedCurve;
        /// <summary>054 FR-23 컷 각(°, + 오른쪽). 컷이 아니면 0.</summary>
        public float Cut;
        /// <summary>054 FR-23 디딤 발·프레임 (컷 클립). 왼발 true.</summary>
        public bool PlantLeft;
        public int PlantFrame;
        /// <summary>054 발 고정: 발별 접지 구간. 왼발 = StanceL, 오른발 = StanceR.</summary>
        public StanceSpan[] StanceL = Array.Empty<StanceSpan>(), StanceR = Array.Empty<StanceSpan>();
        public int Index, Frames;
        public bool Loop;
        public float Speed = float.NaN;
        public int Dir = -1, HitDir = int.MinValue;
        public float RootYaw;
        public Vec2 Root;
        public float StanceL0, StanceL1, StanceR0, StanceR1;
        public bool HasContact;
        public int ContactFrame;
        public BodyPart ContactPart;
        public Vec3 ContactPoint;
        public ContactRule Rule;
        /// <summary>080 FR-04: 손 접촉 클립의 접촉 프레임 어깨(위팔 머리, 루트 기준)·팔 길이(기준 키). <see cref="ArmLength"/> = 0이면 손 IK 없음.</summary>
        public Vec3 ShoulderL, ShoulderR;
        public float ArmLength;
        /// <summary>062 FR-11 손 포즈 이름 (open·relax·half·fist). 태그가 없으면 null → <see cref="HandPoseTable"/> 기본(open).</summary>
        public string HandPose;
        /// <summary>062: <see cref="ClipLibrary.HandPoses"/> 포즈 인덱스 (Parse가 채운다, 표가 없으면 −1).</summary>
        public int HandPoseIndex = -1;
        /// <summary>062 FR-21: 프레임별(30 Hz, 0..Frames) 골반 가속도 m/s² (선수 = Unity 좌표). 옛 파일이면 null.</summary>
        public Vec3[] PelvisAccel;
        /// <summary>060 FR-82 세리머니 태그: 정점 프레임(없으면 −1), 달리며 하는 동작(055 보법 내장), 접촉 프레임(없으면 −1)·접촉 손바닥(루트 기준), 무릎 지지 구간(프레임, 없으면 −1).</summary>
        public int CelApex = -1, CelTouchFrame = -1, CelKneeFrom = -1, CelKneeTo = -1;
        public bool CelRunning;
        public Vec3 CelPalmL, CelPalmR;
        public Vec2 CelRootMove;
        public bool IsCelebration => CelApex >= 0;
        public float ApproachMin = -180, ApproachMax = 180, BallHeightMin, BallHeightMax = 3, BallSpeedMin, BallSpeedMax = 40;

        public float Length => Frames / Fps;
        public float ContactTime => ContactFrame / Fps;
    }

    /// <summary>클립 태그 모음 (specs/043 FR-32). 인덱스 = 파일 순서 = 생성기 고정 순서.</summary>
    /// <summary>엔티티의 정면 원형 로코모션 클립 (055). 값 타입 — 할당 없음.</summary>
    public readonly struct LocoStyle
    {
        public readonly bool Valid;
        public readonly int Run, SprintLo, SprintHi;
        /// <summary>sprint 극단 hi 가중치 (0 = lo만).</summary>
        public readonly float Jitter;

        public LocoStyle(int run, int sprintLo, int sprintHi, float jitter)
        {
            Valid = true;
            Run = run;
            SprintLo = sprintLo;
            SprintHi = sprintHi;
            Jitter = jitter;
        }
    }

    public sealed class ClipLibrary
    {
        readonly List<ClipInfo> _clips = new List<ClipInfo>();
        readonly Dictionary<string, int> _byId = new Dictionary<string, int>(StringComparer.Ordinal);
        readonly int[,] _loco = new int[5, 8];

        public int Count => _clips.Count;
        /// <summary>062 FR-11 손 포즈 표 (clips.json "handPoses"). 옛 파일이면 null.</summary>
        public HandPoseTable HandPoses { get; private set; }
        public int IdleIndex { get; private set; } = -1;
        public ClipInfo Get(int i) => _clips[i];
        public int IndexOf(string id) => id != null && _byId.TryGetValue(id, out var i) ? i : -1;

        public bool TryGet(string id, out ClipInfo c)
        {
            int i = IndexOf(id);
            c = i >= 0 ? _clips[i] : null;
            return i >= 0;
        }

        /// <summary>
        /// 선수 원형 → 정면 로코모션 원형 클립 (055 FR-50~52). 원형 run_f_&lt;s&gt;와 sprint_f_&lt;s&gt;_lo·_hi(GK는 sprint_f_gk 하나).
        /// 원형이 없거나 클립이 없으면 Valid = false (공유 클립을 쓴다). 엔티티마다 한 번 — 매 프레임 문자열 연결 없음.
        /// </summary>
        public LocoStyle Style(in RunStyleChoice choice)
        {
            var key = choice.RunKey;
            if (key == null) return default;
            int run = IndexOf("run_f_" + key);
            int lo = IndexOf("sprint_f_" + key + "_lo"), hi = IndexOf("sprint_f_" + key + "_hi");
            if (lo < 0 && hi < 0) lo = hi = IndexOf("sprint_f_" + key);
            if (run < 0 || lo < 0 || hi < 0) return default;
            return new LocoStyle(run, lo, hi, Math.Max(0f, Math.Min(1f, choice.Jitter)));
        }

        /// <summary>보법·방향(0~7, 45° 간격, 0 정면·2 오른쪽)의 로코모션 클립. 없으면 −1.</summary>
        public int Locomotion(Gait g, int dir) => _loco[(int)g, ((dir % 8) + 8) % 8];

        static float F(object o) => (float)(double)o;
        static List<object> L(JsonObject o, string k) => o.TryGet(k, out var v) ? v as List<object> : null;

        static string S(JsonObject o, string k) => o.TryGet(k, out var v) ? v as string : null;

        static StanceSpan[] Spans(List<object> arr)
        {
            if (arr == null || arr.Count == 0) return Array.Empty<StanceSpan>();
            var o = new StanceSpan[arr.Count];
            for (int i = 0; i < o.Length; i++)
            {
                var r = (List<object>)arr[i];
                o[i] = new StanceSpan(F(r[0]), F(r[1]), F(r[2]), F(r[3]), F(r[4]), F(r[5]));
            }
            return o;
        }

        public static ClipLibrary Parse(string json)
        {
            var root = (JsonObject)JsonReader.Parse(json);
            if (!root.TryGet("schemaVersion", out var sv) || (double)sv != 1) throw new FormatException("clips.json schemaVersion 1 아님");
            root.TryGet("clips", out var arr);
            var lib = new ClipLibrary();
            for (int g = 0; g < 5; g++)
                for (int d = 0; d < 8; d++)
                    lib._loco[g, d] = -1;
            foreach (var item in (List<object>)arr)
            {
                var o = (JsonObject)item;
                var c = new ClipInfo
                {
                    Id = S(o, "id"), Group = S(o, "group"), Gait = S(o, "gait"), Outcome = S(o, "outcome"), Kind = S(o, "kind"),
                    Style = S(o, "style"), Variant = S(o, "variant"), HandPose = S(o, "handPose"),
                    Index = lib._clips.Count,
                };
                o.TryGet("frames", out var fr);
                c.Frames = (int)(double)fr;
                c.Loop = o.TryGet("loop", out var lp) && lp is bool b && b;
                if (o.TryGet("speed", out var sp)) c.Speed = F(sp);
                if (o.TryGet("dir", out var dr)) c.Dir = (int)(double)dr;
                if (o.TryGet("hitDir", out var hd)) c.HitDir = (int)(double)hd;
                var ks = S(o, "kickStyle");
                if (ks != null) c.KickStyle = (KickArchetype)int.Parse(ks.Substring(1), CultureInfo.InvariantCulture);
                var sc = L(o, "speedCurve");
                if (sc != null)
                {
                    c.SpeedCurve = new float[sc.Count];
                    for (int i = 0; i < sc.Count; i++) c.SpeedCurve[i] = F(sc[i]);
                }
                if (o.TryGet("rootYaw", out var ry)) c.RootYaw = F(ry);
                var rt = L(o, "root");
                if (rt != null) c.Root = new Vec2(F(rt[0]), F(rt[1]));
                var ap = L(o, "approach");
                if (ap != null) { c.ApproachMin = F(ap[0]); c.ApproachMax = F(ap[1]); }
                var bh = L(o, "ballHeight");
                if (bh != null) { c.BallHeightMin = F(bh[0]); c.BallHeightMax = F(bh[1]); }
                var bs = L(o, "ballSpeed");
                if (bs != null) { c.BallSpeedMin = F(bs[0]); c.BallSpeedMax = F(bs[1]); }
                if (o.TryGet("stance", out var st))
                {
                    var so = (JsonObject)st;
                    var l = L(so, "Left");
                    var r = L(so, "Right");
                    c.StanceL0 = F(l[0]); c.StanceL1 = F(l[1]); c.StanceR0 = F(r[0]); c.StanceR1 = F(r[1]);
                }
                if (o.TryGet("celebration", out var ce) && ce is JsonObject cel)
                {
                    cel.TryGet("apex", out var ax);
                    c.CelApex = (int)(double)ax;
                    c.CelRunning = cel.TryGet("running", out var rn) && rn is bool rb && rb;
                    var rm = L(cel, "rootMove");
                    if (rm != null) c.CelRootMove = new Vec2(F(rm[0]), F(rm[1]));
                    var kn = L(cel, "kneeSupport");
                    if (kn != null) { c.CelKneeFrom = (int)F(kn[0]); c.CelKneeTo = (int)F(kn[1]); }
                    if (cel.TryGet("touch", out var tc) && tc is JsonObject to)
                    {
                        to.TryGet("frame", out var tf);
                        c.CelTouchFrame = (int)(double)tf;
                        var palms = L(to, "palms");
                        if (palms != null)
                        {
                            var a = (List<object>)palms[0];
                            var b2 = (List<object>)palms[1];
                            c.CelPalmL = new Vec3(F(a[0]), F(a[1]), F(a[2]));
                            c.CelPalmR = new Vec3(F(b2[0]), F(b2[1]), F(b2[2]));
                        }
                    }
                }
                if (o.TryGet("contact", out var ct) && ct is JsonObject co)
                {
                    c.HasContact = true;
                    co.TryGet("frame", out var cf);
                    c.ContactFrame = (int)(double)cf;
                    c.ContactPart = (BodyPart)Enum.Parse(typeof(BodyPart), S(co, "part"));
                    var pt = L(co, "point");
                    c.ContactPoint = new Vec3(F(pt[0]), F(pt[1]), F(pt[2]));
                    co.TryGet("rule", out var ru);
                    var rr = (JsonObject)ru;
                    float G(string k) => rr.TryGet(k, out var v) ? F(v) : 0f;
                    c.Rule = new ContactRule(S(rr, "bone"), S(rr, "toward"), G("t"), G("up"), G("fwd"), G("side"), S(rr, "basis") == "foot");
                    var sh = L(co, "shoulders");
                    if (sh != null && co.TryGet("armLength", out var al))
                    {
                        var a = (List<object>)sh[0];
                        var b2 = (List<object>)sh[1];
                        c.ShoulderL = new Vec3(F(a[0]), F(a[1]), F(a[2]));
                        c.ShoulderR = new Vec3(F(b2[0]), F(b2[1]), F(b2[2]));
                        c.ArmLength = F(al);
                    }
                }
                if (o.TryGet("cut", out var cu)) c.Cut = F(cu);
                if (o.TryGet("plantFrame", out var pf)) c.PlantFrame = (int)(double)pf;
                c.PlantLeft = S(o, "plantFoot") == "Left";
                var pa = L(o, "pelvisAccel");
                if (pa != null)
                {
                    c.PelvisAccel = new Vec3[pa.Count];
                    for (int i = 0; i < pa.Count; i++) { var v = (List<object>)pa[i]; c.PelvisAccel[i] = new Vec3(F(v[0]), F(v[1]), F(v[2])); }
                }
                if (o.TryGet("stancePaths", out var sp2) && sp2 is JsonObject spo)
                {
                    c.StanceL = Spans(L(spo, "Left"));
                    c.StanceR = Spans(L(spo, "Right"));
                }
                lib._byId[c.Id] = c.Index;
                lib._clips.Add(c);
                if (c.Id == "idle") lib.IdleIndex = c.Index;
                if (c.Group == "locomotion" && c.Loop && c.Gait != null && c.Dir >= 0 && c.Dir % 45 == 0 && c.Style == null)
                {
                    int g = c.Gait switch { "walk" => 1, "jog" => 2, "run" => 3, "sprint" => 4, _ => -1 };
                    if (g > 0) lib._loco[g, c.Dir / 45] = c.Index;
                }
            }
            // 062 FR-11: 손 포즈 표 + 클립별 인덱스
            if (root.TryGet("handPoses", out var hp) && hp is JsonObject hpo)
            {
                lib.HandPoses = HandPoseTable.Parse(hpo);
                foreach (var c in lib._clips) c.HandPoseIndex = lib.HandPoses.IndexOf(c.HandPose);
            }
            return lib;
        }
    }
}
