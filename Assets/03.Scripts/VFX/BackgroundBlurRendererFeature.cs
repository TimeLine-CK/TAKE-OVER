using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.RenderGraphModule.Util;
using UnityEngine.Rendering.Universal;

public sealed class BackgroundBlurRendererFeature : ScriptableRendererFeature
{
    private sealed class BlurPass : ScriptableRenderPass
    {
        public BackgroundBlur Source;

        public override void RecordRenderGraph(RenderGraph graph, ContextContainer frameData)
        {
            UniversalResourceData resources = frameData.Get<UniversalResourceData>();
            if (Source == null || resources.isActiveTargetBackBuffer)
            {
                return;
            }

            TextureHandle color = resources.activeColorTexture;
            TextureDesc descriptor = color.GetDescriptor(graph);
            descriptor.name = "BackgroundBlurHorizontal";
            descriptor.clearBuffer = false;
            TextureHandle temporary = graph.CreateTexture(descriptor);

            var horizontal = new RenderGraphUtils.BlitMaterialParameters(color, temporary, Source.BlurMaterial, 0);
            graph.AddBlitPass(horizontal, "Background Blur Horizontal");
            var vertical = new RenderGraphUtils.BlitMaterialParameters(temporary, color, Source.BlurMaterial, 1);
            graph.AddBlitPass(vertical, "Background Blur Vertical");
        }
    }

    private BlurPass pass;

    public override void Create()
    {
        pass = new BlurPass();
        pass.renderPassEvent = RenderPassEvent.BeforeRenderingPostProcessing;
    }

    public override void AddRenderPasses(ScriptableRenderer renderer, ref RenderingData renderingData)
    {
        if (!BackgroundBlur.TryGet(renderingData.cameraData.camera, out BackgroundBlur blur))
        {
            return;
        }

        pass.Source = blur;
        renderer.EnqueuePass(pass);
    }
}
