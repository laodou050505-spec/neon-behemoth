// 音频导入：音乐流式 Vorbis（省内存），音效 / 循环解压到内存 ADPCM 单声道（零延迟）
using UnityEditor;
using UnityEngine;

namespace Monster.EditorTools
{
    public class AudioImport : AssetPostprocessor
    {
        void OnPreprocessAudio()
        {
            var p = assetPath.Replace((char)92, (char)47);
            if (!p.Contains("/_Monster/Resources/Audio/")) return;
            var ai = (AudioImporter)assetImporter;
            bool music = p.Contains("/music_");
            // 12-19 内存瘦身：长广播语音（vo_*）与环境底噪（amb_*）改为 CompressedInMemory + Vorbis，避免 66 条语音全解压常驻 23MB+ 内存
            bool longClip = p.Contains("/vo_") || p.Contains("/amb_");
            ai.forceToMono = !music;
            var s = new AudioImporterSampleSettings
            {
                loadType = music ? AudioClipLoadType.Streaming : longClip ? AudioClipLoadType.CompressedInMemory : AudioClipLoadType.DecompressOnLoad,
                compressionFormat = (music || longClip) ? AudioCompressionFormat.Vorbis : AudioCompressionFormat.ADPCM,
                quality = music ? 0.6f : longClip ? 0.55f : 1f,
                sampleRateSetting = AudioSampleRateSetting.OptimizeSampleRate,
            };
            ai.defaultSampleSettings = s;
            ai.SetOverrideSampleSettings("Android", s);
        }
    }
}
