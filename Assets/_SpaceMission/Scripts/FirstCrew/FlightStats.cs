using Unity.Profiling;
using UnityEngine;
using UnityEngine.XR.ARFoundation;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace FirstCrew
{
    public sealed partial class FirstCrewGame
    {
        ProfilerRecorder batches, triangles;
        int frames, lowSamples;
        float sampleDuration;
        UniversalRenderPipelineAsset pipeline;
        float originalScale;
        bool counters;
        void SampleRuntime(float dt)
        {
            if(page!=Page.Play || mission.Blocked)
            {
                sampleDuration=0;frames=lowSamples=0;
                return;
            }
            if(!counters)
            {
                counters=true;
                batches=ProfilerRecorder.StartNew(ProfilerCategory.Render,"Draw Calls Count");
                triangles=ProfilerRecorder.StartNew(ProfilerCategory.Render,"Triangles Count");
                pipeline=GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
                if(pipeline)originalScale=pipeline.renderScale;
                int total=0;
                foreach(var filter in station.Root.GetComponentsInChildren<MeshFilter>(true))
                    if(filter.sharedMesh)total+=filter.sharedMesh.triangles.Length/3;
                Debug.Log($"[FirstCrew] modelTris={total} screen={Screen.width}x{Screen.height}");
            }
            frames++;sampleDuration+=dt;
            if(sampleDuration<5)return;
            float fps=frames/sampleDuration;
            string tracking=training?"practice":anchor?anchor.trackingState.ToString():ARSession.state.ToString();
            Debug.Log($"[FirstCrew] stage={mission.Completed} fps5={fps:F1} draws={(batches.Valid?batches.LastValue:-1)} tris={(triangles.Valid?triangles.LastValue:-1)} tracking={tracking}");
            lowSamples=fps<27?lowSamples+1:0;
            if(pipeline && lowSamples>=2 && pipeline.renderScale>.78f)
            {
                pipeline.renderScale=Mathf.Max(.78f,pipeline.renderScale-.10f);
                lowSamples=0;
            }
            frames=0;sampleDuration=0;
        }
        void ReleaseCounters()
        {
            if(batches.Valid)batches.Dispose();
            if(triangles.Valid)triangles.Dispose();
            if(pipeline)pipeline.renderScale=originalScale;
        }
    }
}
