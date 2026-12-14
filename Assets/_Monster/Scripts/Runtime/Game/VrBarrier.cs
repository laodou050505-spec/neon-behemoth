// 12-14 用户：攻击区边缘做不规则的隐形屏障 —— 平时看不见，只在碰到的地方出效果；扔出去的东西落在边界上；大招打到屏障和物体时有水花溅开、流到地面。
// 这里只管几何（逻辑层 MonsterGame 和表现层 GameView 共用）：
//   · 底边轮廓 R(θ)：以城区中心为原点的圆角方（超椭圆，指数 6）× 低频起伏（3 / 5 / 8 / 13 次谐波，随机相位）→ 离城边 0.1～0.45m 不等，不规则但不会有尖角
//   · 离地 Hw（1.45m，高过所有楼和眼睛）以下是竖直的墙（扔的东西、平射的大招都打在直墙上，水贴着墙竖直流到地面，不会切进外圈高楼）；
//     再往上是收拢的椭圆顶盖（高 h 处水平半径 = R(θ) × √(1 − ((h − Hw)/(H − Hw))²)），总高 H，往天上射的大招也有落点
//   · F(p) = 水平距离 ÷ 那个高度的半径：< 1 在里面，> 1 在外面
// 只在 VR 用：MR 的城摆在真实家具上，飞出边缘掉到真实地板本来就对
using UnityEngine;

namespace Monster.Game
{
    public class VrBarrier
    {
        public readonly Zone zone; public readonly Vector3 c; public readonly float ground, H, Hw;
        readonly Vector3 u, v;
        const int N = 720;
        readonly float[] R = new float[N + 1];
        public float MinR { get; private set; } = float.MaxValue;

        public VrBarrier(Zone z, int seed)
        {
            zone = z; u = z.u; v = z.v; ground = z.origin.y;
            c = z.origin + z.u * (z.w * 0.5f) + z.v * (z.h * 0.5f); c.y = ground;
            float hw = z.w * 0.5f, hh = z.h * 0.5f;
            Hw = Mathf.Max(hw, hh) * 0.52f; H = Hw + Mathf.Max(hw, hh) * 0.46f;   // 5.6m 的城 → 直墙 1.45m、顶 2.75m（眼高在地面上 0.85m 左右，楼最高约 1.35m）
            float A = hw - 0.27f, B = hh - 0.27f; const float P = 6;
            var rng = new System.Random(seed);
            float Ph() => (float)(rng.NextDouble() * Mathf.PI * 2);
            float p3 = Ph(), p5 = Ph(), p8 = Ph(), p13 = Ph();
            for (int i = 0; i <= N; i++)
            {
                float th = -Mathf.PI + i * (2 * Mathf.PI / N), cs = Mathf.Abs(Mathf.Cos(th)), sn = Mathf.Abs(Mathf.Sin(th));
                float se = 1f / Mathf.Pow(Mathf.Pow(cs / A, P) + Mathf.Pow(sn / B, P), 1f / P);
                float wob = 0.022f * Mathf.Sin(3 * th + p3) + 0.018f * Mathf.Sin(5 * th + p5) + 0.01f * Mathf.Sin(8 * th + p8) + 0.005f * Mathf.Sin(13 * th + p13);
                float edge = Mathf.Min(cs > 1e-4f ? hw / cs : 1e9f, sn > 1e-4f ? hh / sn : 1e9f);   // 这个方向上城边离中心多远
                R[i] = Mathf.Clamp(se * (1 + wob), edge - 0.8f, edge - 0.1f);
                MinR = Mathf.Min(MinR, R[i]);
            }
            R[N] = R[0];
        }

        public float RAt(float th)
        {
            float f = (th + Mathf.PI) / (2 * Mathf.PI) * N; f = Mathf.Repeat(f, N);
            int i = (int)f; return Mathf.Lerp(R[i], R[i + 1], f - i);
        }

        /// <summary>肯定还在里面（离中心不到最小半径的 95%，而且没高过穹顶的“直墙段”）：大量碎块逐帧检查时先用这个跳过</summary>
        public bool DeepIn(Vector3 p) { var d = p - c; d.y = 0; float r = MinR * 0.95f; return d.sqrMagnitude < r * r && p.y - ground < Hw; }

        /// <summary>碎块 / 瓦砾这一帧从 a 走到 b：穿出屏障就退回屏障里面，往外的速度变成一点回弹（返回 true = 撞上了）</summary>
        public bool Bounce(Vector3 a, ref Vector3 b, ref Vector3 vel, out Vector3 hit)
        {
            hit = b;
            if (DeepIn(b) || !Cross(a, b, out hit)) return false;
            var n = Normal(hit); float vn = Vector3.Dot(vel, n);
            if (vn > 0) vel = (vel - n * vn) * 0.35f - n * vn * 0.15f;
            b = hit - n * 0.01f; return true;
        }

        /// <summary>&lt; 1 在屏障里面，&gt; 1 在外面</summary>
        public float F(Vector3 p)
        {
            var d = p - c; float x = Vector3.Dot(d, u), y = Vector3.Dot(d, v), h = p.y - ground;
            float k = (h - Hw) / (H - Hw), s = h <= Hw ? 1 : 1 - k * k;
            if (s <= 1e-4f) return 99;
            return Mathf.Sqrt(x * x + y * y) / (RAt(Mathf.Atan2(y, x)) * Mathf.Sqrt(s));
        }

        /// <summary>屏障面上的点：方位 th，沿经线 q（0 = 墙脚，0.5 = 直墙顶，1 = 穹顶正中）</summary>
        public Vector3 Point(float th, float q)
        {
            float r = RAt(th), h;
            if (q <= 0.5f) h = Hw * q * 2;
            else { float ph = (q - 0.5f) * Mathf.PI; r *= Mathf.Cos(ph); h = Hw + (H - Hw) * Mathf.Sin(ph); }
            return c + (u * Mathf.Cos(th) + v * Mathf.Sin(th)) * r + Vector3.up * h;
        }

        /// <summary>点 p 所在方位、贴地的那一圈墙脚</summary>
        public Vector3 Foot(Vector3 p)
        {
            var d = p - c; float th = Mathf.Atan2(Vector3.Dot(d, v), Vector3.Dot(d, u));
            return Point(th, 0);
        }

        /// <summary>往外的法线（数值梯度）</summary>
        public Vector3 Normal(Vector3 p)
        {
            const float e = 0.01f; float f0 = F(p);
            var g = new Vector3(F(p + Vector3.right * e) - f0, F(p + Vector3.up * e) - f0, F(p + Vector3.forward * e) - f0);
            return g.sqrMagnitude > 1e-12f ? g.normalized : (p - c).normalized;
        }

        /// <summary>a 在里面、b 在外面：二分出穿过屏障的那一点</summary>
        public bool Cross(Vector3 a, Vector3 b, out Vector3 hit)
        {
            hit = b;
            if (F(b) <= 1 || F(a) > 1) return false;
            for (int i = 0; i < 12; i++) { var m = (a + b) * 0.5f; if (F(m) > 1) b = m; else a = m; }
            hit = (a + b) * 0.5f; return true;
        }

        /// <summary>从 o 沿 d 走 max 以内第一次穿出屏障的距离（没穿出 = −1）。起点已经在外面也算 −1</summary>
        public float Ray(Vector3 o, Vector3 d, float max)
        {
            if (F(o) > 1) return -1;
            const float step = 0.04f; float t0 = 0;
            for (float t = step; t0 < max; t += step)
            {
                t = Mathf.Min(t, max);
                if (F(o + d * t) > 1)
                {
                    float a = t0, b = t;
                    for (int i = 0; i < 12; i++) { float m = (a + b) * 0.5f; if (F(o + d * m) > 1) b = m; else a = m; }
                    return (a + b) * 0.5f;
                }
                t0 = t; if (t >= max) break;
            }
            return -1;
        }
    }
}
