using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEditor.Rendering;
using UnityEngine.Rendering.Universal;

namespace VoiceHunt.Modding.EditorTools
{
    /// <summary>
    /// Checks that the project's graphics settings match Voice Haunt's. The game draws with URP's GPU Resident Drawer,
    /// which needs shader variants (DOTS_INSTANCING_ON) that Unity strips from a map's bundle unless the project uses the
    /// same setup. Without them the game has to swap the map's materials to its own shaders while loading (slower), and
    /// shaders it doesn't have, like the modder's own Shader Graphs, are invisible.
    /// </summary>
    public static class GraphicsSettingsCheck
    {
        public static void Run(List<MapCheck> checks)
        {
            if (GraphicsSettings.defaultRenderPipeline is not UniversalRenderPipelineAsset)
            {
                checks.Add(new MapCheck(CheckSeverity.Warning,
                    "This project doesn't use the Universal Render Pipeline (URP). Voice Haunt does, so set a URP asset in Project Settings → Graphics, or the map can look wrong in game."));
                return;
            }

            var problems = FindProblems();
            if (problems.Count == 0)
                return;

            checks.Add(new MapCheck(CheckSeverity.Warning,
                $"Your graphics settings don't match Voice Haunt's ({string.Join("; ", problems)}). " +
                "The map takes longer to load because the game has to convert its materials, and custom shaders may be invisible in game.",
                null, "Match Voice Haunt", Fix));
        }

        private const string BrgStrippingProperty = "m_BrgStripping";

        private static List<string> FindProblems()
        {
            var problems = new List<string>();

            if (EditorGraphicsSettings.batchRendererGroupShaderStrippingMode != BatchRendererGroupStrippingMode.KeepAll)
                problems.Add("BatchRendererGroup Variants in Project Settings → Graphics should be Keep All");

            var assets = UrpAssets();
            var withoutDrawer = assets.Where(asset => asset.gpuResidentDrawerMode != GPUResidentDrawerMode.InstancedDrawing).ToList();
            if (withoutDrawer.Count > 0)
                problems.Add($"GPU Resident Drawer should be Instanced Drawing on {Names(withoutDrawer)}");

            var notForwardPlus = Renderers(assets).Where(renderer => renderer.renderingMode != RenderingMode.ForwardPlus).ToList();
            if (notForwardPlus.Count > 0)
                problems.Add($"Rendering Path should be Forward+ on {Names(notForwardPlus)}");

            return problems;
        }

        private static void Fix()
        {
            var graphicsSettings = new SerializedObject(GraphicsSettings.GetGraphicsSettings());
            var brgStripping = graphicsSettings.FindProperty(BrgStrippingProperty);
            if (brgStripping != null)
            {
                brgStripping.intValue = (int)BatchRendererGroupStrippingMode.KeepAll;
                graphicsSettings.ApplyModifiedProperties();
            }
            else
                Debug.LogWarning("[Voice Haunt] Couldn't set BatchRendererGroup Variants automatically. Set it to Keep All in Project Settings → Graphics.");

            var assets = UrpAssets();
            foreach (var asset in assets.Where(asset => asset.gpuResidentDrawerMode != GPUResidentDrawerMode.InstancedDrawing))
            {
                Undo.RecordObject(asset, "Match Voice Haunt graphics settings");
                asset.gpuResidentDrawerMode = GPUResidentDrawerMode.InstancedDrawing;
                EditorUtility.SetDirty(asset);
            }

            foreach (var renderer in Renderers(assets).Where(renderer => renderer.renderingMode != RenderingMode.ForwardPlus))
            {
                Undo.RecordObject(renderer, "Match Voice Haunt graphics settings");
                renderer.renderingMode = RenderingMode.ForwardPlus;
                EditorUtility.SetDirty(renderer);
            }

            AssetDatabase.SaveAssets();
            Debug.Log("[Voice Haunt] Graphics settings now match Voice Haunt's. Build the map again to include the change.");
        }

        /// <summary>The URP assets the project can build with: the default one and every quality level's.</summary>
        private static List<UniversalRenderPipelineAsset> UrpAssets()
        {
            var assets = new List<UniversalRenderPipelineAsset>();
            if (GraphicsSettings.defaultRenderPipeline is UniversalRenderPipelineAsset defaultAsset)
                assets.Add(defaultAsset);
            for (var i = 0; i < QualitySettings.names.Length; i++)
            {
                if (QualitySettings.GetRenderPipelineAssetAt(i) is UniversalRenderPipelineAsset asset && !assets.Contains(asset))
                    assets.Add(asset);
            }
            return assets;
        }

        private static List<UniversalRendererData> Renderers(IEnumerable<UniversalRenderPipelineAsset> assets)
        {
            var renderers = new List<UniversalRendererData>();
            foreach (var asset in assets)
            {
                foreach (var data in asset.rendererDataList)
                {
                    if (data is UniversalRendererData renderer && !renderers.Contains(renderer))
                        renderers.Add(renderer);
                }
            }
            return renderers;
        }

        private static string Names(IEnumerable<Object> objects)
        {
            var names = objects.Select(o => o.name).ToList();
            return names.Count <= 3 ? string.Join(", ", names) : $"{string.Join(", ", names.Take(3))} and {names.Count - 3} more";
        }
    }
}
