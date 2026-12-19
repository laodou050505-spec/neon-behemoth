// 楼模块导入设置：Resources/Modules/ 下的 FBX 读写开启、不导入材质 / 动画、法线按导入（P2 的硬边）；
// 导入后把平滑法线烘进 UV3（描边沿它外扩，硬边处不会裂开）。贴图 2K、开 mipmap、高质量压缩。
using UnityEditor;
using UnityEngine;

namespace Monster.EditorTools
{
    public class ModuleImport : AssetPostprocessor
    {
        bool IsModule => assetPath.Replace('\\', '/').Contains("/Resources/Modules/");

        void OnPreprocessModel()
        {
            if (!IsModule) return;
            var m = (ModelImporter)assetImporter;
            m.isReadable = true;
            m.materialImportMode = ModelImporterMaterialImportMode.None;
            m.importAnimation = false;
            m.animationType = ModelImporterAnimationType.None;
            m.importCameras = false; m.importLights = false;
            m.importNormals = ModelImporterNormals.Import;
            m.meshCompression = ModelImporterMeshCompression.Off;
            m.globalScale = 1; m.useFileScale = true;
            m.bakeAxisConversion = true;
        }

        void OnPostprocessModel(GameObject root)
        {
            if (!IsModule) return;
            foreach (var mf in root.GetComponentsInChildren<MeshFilter>())
                if (mf.sharedMesh) CityMeshes.BakeSmoothNormals(mf.sharedMesh);
        }

        void OnPreprocessTexture()
        {
            var p = assetPath.Replace('\\', '/');
            if (!p.Contains("/_Monster/Resources/")) return;
            var t = (TextureImporter)assetImporter;
            if (IsModule)
            {
                var file = System.IO.Path.GetFileNameWithoutExtension(assetPath);
                // normal = 法线贴图；mask（金属 / AO / 光滑度）是线性数据，不能做 sRGB 转换
                if (file == "normal") t.textureType = TextureImporterType.NormalMap;
                t.sRGBTexture = file != "mask" && file != "normal";
                t.maxTextureSize = 2048;
                t.mipmapEnabled = true;
                t.textureCompression = TextureImporterCompression.CompressedHQ;
                t.anisoLevel = 4;
            }
            // 12-19 为 Resources 下全部贴图开启 Android ASTC 硬件压缩（UI/招牌用 ASTC 4x4 保文字锐度，建筑/环境用 ASTC 6x6 省显存带宽）
            bool highSharp = p.Contains("/Signs/") || p.Contains("/UI/") || p.Contains("/Comics/") || p.Contains("/Graffiti/");
            var and = t.GetPlatformTextureSettings("Android");
            and.overridden = true;
            and.maxTextureSize = Mathf.Min(t.maxTextureSize > 0 ? t.maxTextureSize : 2048, 2048);
            and.format = highSharp ? TextureImporterFormat.ASTC_4x4 : TextureImporterFormat.ASTC_6x6;
            and.compressionQuality = 50;
            t.SetPlatformTextureSettings(and);
        }
    }
}
