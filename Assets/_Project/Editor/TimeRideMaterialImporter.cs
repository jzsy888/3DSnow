using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace SnowGame.Prototype.Editor
{
    // Preserve the FBX palette and alpha when importing these Blender assets into URP.
    public sealed class TimeRideMaterialImporter : AssetPostprocessor
    {
        void OnPostprocessMaterial(Material material)
        {
            if (!assetPath.StartsWith("Assets/_Project/Art/TimeRide/")) return;
            Color color = material.color;
            Color glow = material.HasProperty("_EmissionColor") ? material.GetColor("_EmissionColor") : Color.black;
            float metallic = material.HasProperty("_Metallic") ? material.GetFloat("_Metallic") : 0f;
            float smoothness = material.HasProperty("_Glossiness") ? material.GetFloat("_Glossiness") : .25f;
            material.shader = Shader.Find("Universal Render Pipeline/Lit");
            material.SetColor("_BaseColor", color);
            material.SetFloat("_Smoothness", smoothness);
            material.SetFloat("_Metallic", metallic);
            material.enableInstancing = true;
            if (glow.maxColorComponent > .01f)
            {
                material.EnableKeyword("_EMISSION");
                material.SetColor("_EmissionColor", glow);
            }
            if (color.a < .99f)
            {
                material.SetFloat("_Surface", 1);
                material.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
                material.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
                material.SetFloat("_ZWrite", 0);
                material.SetFloat("_Cull", (float)CullMode.Off);
                material.SetOverrideTag("RenderType", "Transparent");
                material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                material.renderQueue = (int)RenderQueue.Transparent;
                material.SetShaderPassEnabled("ShadowCaster", false);
            }
        }
    }
}
