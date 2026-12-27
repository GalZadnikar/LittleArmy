using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;

namespace DawnOfPlay.LittleSoilders
{
    /// <summary>
    /// URP renderer feature: one full-screen pass that paints the fog of war over the finished picture (after the particles,
    /// before post-processing). It lives on the URP renderer assets (the builder adds it) and costs nothing while the fog is off.
    /// </summary>
    public class FogOfWarFeature : ScriptableRendererFeature
    {
        [Tooltip("Material with the LittleSoilders/FogOfWar shader.")]
        public Material material;

        FogPass pass;

        public override void Create()
        {
            pass = new FogPass();
            pass.renderPassEvent = RenderPassEvent.BeforeRenderingPostProcessing;
        }

        public override void AddRenderPasses(ScriptableRenderer renderer, ref RenderingData renderingData)
        {
            if (material == null || pass == null || FogOfWar.Amount <= 0.001f) return;
            if (renderingData.cameraData.cameraType != CameraType.Game) return;
            pass.material = material;
            // the dark look works without the depth texture: on a phone making that copy costs more than the fog itself
            pass.ConfigureInput(FogRules.look == FogLook.Dark ? ScriptableRenderPassInput.None : ScriptableRenderPassInput.Depth);
            renderer.EnqueuePass(pass);
        }

        class FogPass : ScriptableRenderPass
        {
            public Material material;

            class PassData
            {
                public Material material;
            }

            public override void RecordRenderGraph(RenderGraph renderGraph, ContextContainer frameData)
            {
                UniversalResourceData resources = frameData.Get<UniversalResourceData>();
                using (var builder = renderGraph.AddRasterRenderPass<PassData>("LittleSoilders Fog Of War", out PassData data))
                {
                    data.material = material;
                    builder.SetRenderAttachment(resources.activeColorTexture, 0);
                    if (resources.cameraDepthTexture.IsValid()) builder.UseTexture(resources.cameraDepthTexture);
                    builder.SetRenderFunc((PassData d, RasterGraphContext context) =>
                    {
                        // a single triangle that covers the screen; the shader builds it from the vertex id
                        context.cmd.DrawProcedural(Matrix4x4.identity, d.material, 0, MeshTopology.Triangles, 3, 1);
                    });
                }
            }
        }
    }
}
