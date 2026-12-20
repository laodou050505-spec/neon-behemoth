// 声音（全部 Tools/audio_synth.py 程序合成，原创无版权）：音效池（3D 空间音效，城市里发生的事听得出方向）+ 两首背景乐交叉淡变 + 城市底噪。
// 头显切到后台时暂停。
using System.Collections.Generic;
using UnityEngine;

namespace Monster.Game
{
    public class MonsterAudio : MonoBehaviour
    {
        static MonsterAudio inst;
        readonly Dictionary<string, AudioClip> clips = new();
        readonly List<AudioSource> pool = new();
        AudioSource musicA, musicB, amb, amb2; string curMusic; float fade;
        public static float MusicVol = 0.45f, SfxVol = 1f;

        public static MonsterAudio I
        {
            get
            {
                if (inst) return inst;
                inst = new GameObject("MonsterAudio").AddComponent<MonsterAudio>();
                DontDestroyOnLoad(inst.gameObject);
                return inst;
            }
        }

        void Awake()
        {
            AudioSource Src(bool loop) { var s = gameObject.AddComponent<AudioSource>(); s.loop = loop; s.playOnAwake = false; s.spatialBlend = 0; return s; }
            musicA = Src(true); musicB = Src(true); amb = Src(true); amb2 = Src(true);
            if (!Camera.main || !Camera.main.GetComponent<AudioListener>()) { var c = Camera.main; if (c && !FindAnyObjectByType<AudioListener>()) c.gameObject.AddComponent<AudioListener>(); }
        }

        AudioClip Clip(string name)
        {
            if (clips.TryGetValue(name, out var c)) return c;
            return clips[name] = Resources.Load<AudioClip>("Audio/" + name);
        }

        // ───────── 优先级（12-09 改版方案，PICO 反馈“提示音多”）─────────
        // 四档：3 危险（必须听到：受伤 / 来袭预警 / 机甲蓄力 / 心跳）> 2 目标进展（塔倒 / 星级 / 护盾 / 回血）> 1 城里的动作（倒塌 / 爆炸 / 投掷）> 0 细碎声（叮 / 捏 / 翻页）。
        //   · 同一个音效：间隔太短不重复起（档越低间隔越长），同时最多响几个（危险 1、目标 2、动作 4、细碎 2）；
        //   · 危险音起来后 0.6 秒内：细碎声全部丢掉、动作声压到 55%、目标声 80%（让玩家听清“我被打了 / 有东西来了”）；目标声起来后 0.3 秒内细碎声丢掉；
        //   · 音源池满了：挤掉档位最低、播得最久的那个（原来总是挤第 0 个，可能把受伤声挤掉）
        static int Pri(string n) => n switch
        {
            // 12-19 濒死心跳 sfx_heart 降至 1 级，避免高频心跳永久封杀 0 级提示音与压扁爆炸声
            "sfx_hurt" or "sfx_incoming" or "sfx_mech_charge" or "sfx_blackout" or "sfx_win" => 3,
            "sfx_tower_down" or "sfx_star_up" or "sfx_shield" or "sfx_heal" or "sfx_down" or "sfx_mech_down" or "sfx_build" => 2,
            "sfx_clang" or "sfx_pinch" or "ui_hover" or "ui_page" or "ui_press" or "amb_tide" => 0,
            _ => 1,
        };
        static readonly float[] MinGap = { 0.16f, 0.1f, 0.08f, 0.25f };
        static readonly int[] MaxSame = { 2, 4, 2, 1 };
        readonly Dictionary<string, float> lastStart = new();
        readonly Dictionary<AudioSource, int> srcPri = new();
        float dangerT = -9, goalT = -9;

        /// <summary>播一个音效：pos 给定就是 3D（城市里的事），否则 2D（界面）。按优先级可能被丢掉 / 压低（见上）</summary>
        public static void Play(string name, Vector3? pos = null, float vol = 1, float pitch = 1)
        {
            var me = I; var clip = me.Clip(name); if (!clip) return;
            int pr = Pri(name); float now = Time.unscaledTime;
            if (me.lastStart.TryGetValue(name, out var lt) && now - lt < MinGap[pr]) return;
            int same = 0; foreach (var p in me.pool) if (p.isPlaying && p.clip == clip) same++;
            if (same >= MaxSame[pr]) return;
            float sinceDanger = now - me.dangerT, sinceGoal = now - me.goalT;
            if (pr == 0 && (sinceDanger < 0.6f || sinceGoal < 0.3f)) return;
            if (sinceDanger < 0.6f) vol *= pr == 1 ? 0.55f : pr == 2 ? 0.8f : 1;
            AudioSource s = null;
            foreach (var p in me.pool) if (!p.isPlaying) { s = p; break; }
            if (s == null)
            {
                if (me.pool.Count >= 24)
                {
                    // 挤掉档位最低、播得最久的；比自己档位高的不挤（没有可挤的就不播）
                    int bestPr = 99; float bestT = -1;
                    foreach (var p in me.pool)
                    {
                        int q = me.srcPri.TryGetValue(p, out var v) ? v : 1;
                        if (q > pr) continue;
                        if (q < bestPr || (q == bestPr && p.time > bestT)) { bestPr = q; bestT = p.time; s = p; }
                    }
                    if (s == null) return;
                }
                else { var go = new GameObject("sfx"); go.transform.SetParent(me.transform, false); s = go.AddComponent<AudioSource>(); s.playOnAwake = false; s.rolloffMode = AudioRolloffMode.Logarithmic; s.minDistance = 0.4f; s.maxDistance = 6; s.dopplerLevel = 0; me.pool.Add(s); }
            }
            s.transform.position = pos ?? Vector3.zero; s.spatialBlend = pos.HasValue ? 0.85f : 0;
            // 12-19 广播说话时自动温和压低非危险（pr <= 1）战斗爆炸/碰撞音，保证广播人声在激战中依然清晰
            float voiceDuck = pr <= 1 ? Mathf.Lerp(0.55f, 1f, WorldDuck) : 1f;
            s.clip = clip; s.volume = vol * SfxVol * voiceDuck; s.pitch = pitch * Random.Range(0.94f, 1.06f);
            s.priority = 128 - pr * 30;   // 系统层面的声道优先级也跟着排（数字小 = 重要）
            s.Play();
            me.srcPri[s] = pr; me.lastStart[name] = now;
            if (pr == 3) me.dangerT = now; else if (pr == 2) me.goalT = now;
        }

        // ───────── 广播台词（11-13 用户：加集团广播 / 喇叭的喊话）─────────
        // 文件 Resources/Audio/vo_<zh|en>_<键>.wav（Tools/voice_gen.py 生成，台词表 Tools/voice_lines.json）；文件不存在就什么都不做。
        // 一次只说一句：正在说的时候来了新的，重要的（force）打断，不重要的丢掉；说话时背景乐压到四成、环境/世界音效压低，保证人声清晰。
        // 12-19 开场报道（vr*_start / start）播放期间若紧接着触发关内事件广播，顺延排队等前一句说完 0.22s 再接上，绝不腰斩
        AudioSource voice; float duck = 1; string curVoiceKey, queuedVoiceKey; float voiceGapT;
        /// <summary>12-19 广播说话时对环境声与 3D 敌人循环音的自动压低系数（1 = 正常，说话时平滑压到 0.45）</summary>
        public static float WorldDuck = 1f;
        /// <summary>濒死：背景音乐压低一半（HurtOverlay 每帧设）</summary>
        public static bool Strain;
        /// <summary>12-18 战况热度（0..1，随星级 1→5 与核弹倒计时推高，驱动背景乐能量与紧迫感平滑递增）</summary>
        public static float Intensity;
        float smoothInt;
        static bool IsIntroKey(string k) => !string.IsNullOrEmpty(k) && (k == "start" || k.EndsWith("_start"));
        static bool IsCriticalKey(string k) => k is "nuke_launch" or "down" or "win" or "end_news";
        public static bool Voice(string key, bool force = false)
        {
            var me = I; var clip = me.Clip("vo_" + (Loc.En ? "en_" : "zh_") + key); if (!clip) return false;
            if (!me.voice) { me.voice = me.gameObject.AddComponent<AudioSource>(); me.voice.playOnAwake = false; me.voice.spatialBlend = 0; }
            if (me.voice.isPlaying)
            {
                if (!force) return false;
                // 开场报道未播完且新来的是非紧急关内开场广播（如夜市通电/警车封锁等）：顺延排队，不腰斩
                if (IsIntroKey(me.curVoiceKey) && !IsCriticalKey(key) && !IsIntroKey(key))
                {
                    me.queuedVoiceKey = key;
                    me.voiceGapT = 0.22f;
                    return true;
                }
            }
            me.queuedVoiceKey = null;
            me.curVoiceKey = key;
            me.voice.clip = clip; me.voice.volume = Mathf.Clamp01(SfxVol * 1.1f); me.voice.Play();
            return true;
        }
        public static bool Speaking => I.voice && I.voice.isPlaying;
        public static string CurMusic => I.curMusic;

        /// <summary>12-20 切关/重来/返回首页瞬间彻底切断上一关残留语音、待播队列、战斗音效与环境底噪</summary>
        public static void StopAll(bool stopMusic = false)
        {
            if (!inst) return;
            var me = inst;
            me.queuedVoiceKey = null;
            me.curVoiceKey = null;
            me.voiceGapT = 0f;
            if (me.voice && me.voice.isPlaying) me.voice.Stop();
            foreach (var p in me.pool) if (p && p.isPlaying) p.Stop();
            me.ambOn = false;
            if (me.amb && me.amb.isPlaying) me.amb.Stop();
            if (me.amb2 && me.amb2.isPlaying) me.amb2.Stop();
            WorldDuck = 1f;
            Strain = false;
            Intensity = 0f;
            if (stopMusic)
            {
                me.curMusic = null;
                if (me.musicA && me.musicA.isPlaying) me.musicA.Stop();
                if (me.musicB && me.musicB.isPlaying) me.musicB.Stop();
            }
        }

        /// <summary>换背景乐（交叉淡变 1.5 秒）；null = 淡出</summary>
        public static void Music(string name)
        {
            var me = I; if (me.curMusic == name) return;
            me.curMusic = name;
            (me.musicA, me.musicB) = (me.musicB, me.musicA);   // A 是新的
            me.musicA.clip = name != null ? me.Clip(name) : null; me.musicA.volume = 0;
            if (me.musicA.clip) me.musicA.Play();
            me.fade = 0;
        }
        bool ambOn; float ambBaseVol = 0.35f, amb2BaseVol = 0f;
        public static void Ambience(bool on)
        {
            var me = I; me.ambOn = on;
            me.amb.clip = me.Clip("amb_city");
            // 12-19 分场景双轨环境声景（28s 无缝循环、低音量柔和铺底不抢戏）：港湾叠 amb_tide、雨夜叠 amb_rain、5-1/5-2 叠 amb_dome
            bool isWater = VrLevels.On && VrLevels.Cur != null && !string.IsNullOrEmpty(VrLevels.Cur.water);
            bool isRain = (VrLevels.On && VrLevels.Cur != null && VrLevels.Cur.time == "rain");
            bool isDome = VrLevels.On && VrLevels.Cur != null && (VrLevels.Cur.id == "5-1" || VrLevels.Cur.id == "5-2");
            me.ambBaseVol = isRain ? 0.13f : isWater ? 0.14f : isDome ? 0.15f : 0.19f;
            me.amb.pitch = isDome ? 0.94f : isRain ? 0.97f : 1.0f;
            me.amb.volume = on ? me.ambBaseVol * SfxVol * WorldDuck : 0;
            if (on && me.amb.clip && !me.amb.isPlaying) me.amb.Play();
            if (!on && me.amb.isPlaying) me.amb.Stop();

            string subAmb = isDome ? "amb_dome" : isRain ? "amb_rain" : isWater ? "amb_tide" : null;
            if (on && subAmb != null)
            {
                var subClip = me.Clip(subAmb);
                if (subClip)
                {
                    if (me.amb2.clip != subClip) { me.amb2.Stop(); me.amb2.clip = subClip; }
                    me.amb2BaseVol = isDome ? 0.17f : isRain ? 0.21f : 0.19f;
                    me.amb2.pitch = 1.0f;
                    me.amb2.volume = me.amb2BaseVol * SfxVol * WorldDuck;
                    if (!me.amb2.isPlaying) me.amb2.Play();
                }
            }
            else
            {
                me.amb2BaseVol = 0f;
                if (me.amb2.isPlaying) me.amb2.Stop();
            }
        }

        void Update()
        {
            float udt = Time.unscaledDeltaTime;
            fade = Mathf.Min(1, fade + udt / 1.5f);
            bool speaking = voice && voice.isPlaying;
            if (!speaking && !string.IsNullOrEmpty(queuedVoiceKey))
            {
                voiceGapT -= udt;
                if (voiceGapT <= 0f)
                {
                    var nk = queuedVoiceKey; queuedVoiceKey = null;
                    Voice(nk, true);
                    speaking = voice && voice.isPlaying;
                }
            }
            if (!speaking) curVoiceKey = null;
            duck = Mathf.MoveTowards(duck, speaking ? 0.36f : Strain ? 0.5f : 1, udt * 2.5f);
            WorldDuck = Mathf.MoveTowards(WorldDuck, speaking ? 0.45f : 1f, udt * 3.0f);
            if (amb && amb.isPlaying) amb.volume = (ambOn ? ambBaseVol : 0f) * SfxVol * WorldDuck;
            if (amb2 && amb2.isPlaying) amb2.volume = (ambOn ? amb2BaseVol : 0f) * SfxVol * WorldDuck;
            smoothInt = Mathf.MoveTowards(smoothInt, Mathf.Clamp01(Intensity), udt * 0.45f);
            float dynGain = Mathf.Lerp(0.84f, 1.14f, smoothInt);
            float dynPitch = Mathf.Lerp(1.0f, 1.045f, smoothInt);
            musicA.volume = Mathf.Clamp01(fade * MusicVol * duck * dynGain);
            musicB.volume = Mathf.Clamp01((1 - fade) * MusicVol * duck * dynGain);
            musicA.pitch = dynPitch; musicB.pitch = dynPitch;
            if (fade >= 1 && musicB.isPlaying) musicB.Stop();
        }
        void OnApplicationPause(bool p) { AudioListener.pause = p; }

        /// <summary>城市里发生的事 → 音效（GameView.Handle 调）</summary>
        public static void OnEvent(Ev ev, MonsterGame g)
        {
            Vector3? P(int id) => g.city.byId.TryGetValue(id, out var b) ? MonsterGame.TopOf(b) : (Vector3?)null;
            switch (ev.type)
            {
                case "collapse": Play(ev.from - ev.to >= 3 ? "sfx_collapse" : "sfx_smash", P(ev.id), Mathf.Clamp(0.5f + (ev.from - ev.to) * 0.08f, 0.5f, 1)); break;
                case "blast": Play("sfx_blast", ev.pos, Mathf.Clamp01(0.4f + ev.r * 4)); break;
                case "tower_down": Play("sfx_tower_down", P(ev.id)); break;
                case "shield_hit": case "shield_break": Play("sfx_shield", ev.pos ?? P(ev.id)); break;
                case "hurt": Play("sfx_hurt", null, 0.8f); break;
                case "grab": case "uproot": Play("sfx_pinch", null, 0.7f); break;
                case "recog": Play("ui_hover", ev.pos, 0.28f, ev.kind == "wave" || ev.kind == "hug" ? 0.8f : 1.35f); break;   // 12-09 认出手势：很轻的一声“咔”
                case "throw": Play("sfx_throw", null, 0.8f); break;
                case "breath_start": Play("sfx_breath"); break;
                case "star_up": case "counter": Play("sfx_star_up", null, 0.6f); break;
                case "counter_warn": Play("sfx_incoming", null, 0.55f, 0.85f); break;   // 12-09 喘息快结束：低一点的来袭警报，预告反扑
                case "tut_pass": Play("ui_press", null, 0.8f, 1.3f); break;
                case "beam_hit": Play("sfx_blast", ev.pos, 0.7f, 1.25f); break;
                case "clap": Play("sfx_smash", ev.pos, 0.9f, 1.4f); break;
                case "quake": Play("sfx_mech_land", ev.pos, 0.85f, 1.25f); break;
                case "goal_step": Play("ui_press", null, 0.5f, 1.5f); break;                                  // 小目标进度 +1：很轻的一声“嗒”
                case "goal_done": Play("sfx_heal", null, 0.9f, ev.kind == "rage" ? 1.25f : 1f); break;     // 小目标完成：回血 / 怒气的音（怒气调高一点）
            }
        }
    }
}
