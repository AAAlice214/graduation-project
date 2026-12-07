// File: Assets/_Project/Editor/PixelArtImportProcessor.cs
// 自动导入设置：Art/ 下的贴图设 Point 过滤 / 无压缩 / 无 mipmap / PPU=16；
// 音频设为 DecompressOnLoad（短 SFX）或 Streaming（BGM）。
// 设计总纲 §13：像素美术导入参数一次设死。避免每张图手动改 1058 次。
// 这是 Editor 脚本，必须在 Editor 文件夹下；不会被编译进 build。
#if UNITY_EDITOR
using UnityEditor;
using UnityEngine;

namespace BrotatoLike.EditorTools
{
    public class PixelArtImportProcessor : AssetPostprocessor
    {
        const string ART_ROOT = "Assets/_Project/Art/";
        const int PPU = 16;

        void OnPreprocessTexture()
        {
            if (!assetPath.StartsWith(ART_ROOT)) return;
            var ti = (TextureImporter)assetImporter;
            // ⚠️ 必须先设 textureType = Sprite，否则 spriteImportMode 不生效，
            //    LoadAssetAtPath<Sprite> 会全部返回 null（默认是 TextureImporterType.Default）
            ti.textureType = TextureImporterType.Sprite;
            ti.filterMode = FilterMode.Point;
            ti.textureCompression = TextureImporterCompression.Uncompressed;
            ti.mipmapEnabled = false;
            // Repeat 而不是 Clamp：SpriteRenderer 的 Tiled 模式（地面）需要贴图可平铺
            ti.wrapMode = TextureWrapMode.Repeat;
            ti.alphaIsTransparency = true;
            ti.isReadable = false; // 运行时不可读，省内存；需要 ReadPixels 时单独开

            ti.spritePixelsPerUnit = PPU;
            ti.spritePivot = new Vector2(0.5f, 0.5f);

            // 瓦片 / 角色 / 武器 / 道具图标 / 已切好的特效帧都按 Single 处理
            ti.spriteImportMode = SpriteImportMode.Single;
        }

        void OnPreprocessAudio()
        {
            if (!assetPath.StartsWith(ART_ROOT)) return;
            var ai = (AudioImporter)assetImporter;
            // defaultSampleSettings 是 struct，必须先取出副本改完再整体赋回（Unity 6 编译期强制）
            var s = ai.defaultSampleSettings;

            // 10_SFX 短音效 → DecompressOnLoad（量小，要快）
            // 11_BGM 长音乐 → Streaming（不占内存）
            if (assetPath.Contains("10_SFX"))
            {
                s.loadType = AudioClipLoadType.DecompressOnLoad;
                s.compressionFormat = AudioCompressionFormat.Vorbis;
                s.quality = 0.5f;
            }
            else if (assetPath.Contains("11_BGM"))
            {
                s.loadType = AudioClipLoadType.Streaming;
                s.compressionFormat = AudioCompressionFormat.Vorbis;
                s.quality = 0.7f;
            }

            ai.defaultSampleSettings = s;
            ai.forceToMono = true;
            ai.loadInBackground = true;
        }
    }
}
#endif
