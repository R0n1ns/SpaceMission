using FirstCrew;
using UnityEngine;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.SceneManagement;
using UnityEngine.XR.ARFoundation;
using System.Linq;

public static class FirstCrewChecks
{
    static void Check(bool success, string message)
    {
        if (!success) throw new BuildFailedException("FirstCrew: "+message);
    }

    [MenuItem("Space Mission/Verify First Crew")]
    public static void Run()
    {
        const string scenePath="Assets/_SpaceMission/Scenes/MissionAR.unity";
        var scene=UnityEngine.SceneManagement.SceneManager.GetSceneByPath(scenePath);
        bool temporary=!scene.isLoaded;
        if(temporary)scene=EditorSceneManager.OpenScene(scenePath,OpenSceneMode.Additive);
        try
        {
            var game=scene.GetRootGameObjects().Select(o=>o.GetComponent<FirstCrewGame>()).Single(g=>g);
            var obj=new SerializedObject(game);
            foreach(string field in new[]{"rigPrefab","session","face","pilotPrefab","hullShader","skyShader"})
                Check(obj.FindProperty(field).objectReferenceValue,field);
            var rig=(GameObject)obj.FindProperty("rigPrefab").objectReferenceValue;
            Check(rig.GetComponent<ARPlaneManager>() && rig.GetComponent<ARRaycastManager>() &&
                  rig.GetComponentInChildren<ARCameraManager>() && rig.GetComponentInChildren<ARCameraBackground>(),"XR components");
            Check(!((ARSession)obj.FindProperty("session").objectReferenceValue).gameObject.activeSelf,"Session before permission");
        }
        finally { if(temporary)EditorSceneManager.CloseScene(scene,true); }
        for(int pass=0;pass<2;pass++)
        {
            var m=new MissionController();
            var cabin=new SnapPoint(Connector.Cabin,Vector3.zero,Vector3.left);
            var mast=new SnapPoint(Connector.Mast,Vector3.zero,Vector3.forward);
            var fuse=new SnapPoint(Connector.Fuse,Vector3.zero,Vector3.back);
            var ship=new SnapPoint(Connector.Airlock,Vector3.zero,Vector3.right);
            bool Snap(SnapPoint p)=>m.Attach(p,p.Type,.02f,12);
            Check(!m.Dock() && !m.Welcome() && !Snap(cabin) && !m.Deploy(),"skip");
            m.Blocked=true; Check(!m.PlaceCore(),"tracking");m.Blocked=false;
            Check(m.PlaceCore() && !m.PlaceCore() && m.Completed==1,"core");
            Check(!Snap(ship) && !m.Attach(cabin,Connector.Cabin,.041f,0) &&
                  !m.Attach(cabin,Connector.Cabin,.01f,21) && !cabin.Occupied,"miss");
            Check(Snap(cabin) && !Snap(cabin) && !cabin.Fits(Connector.Cabin,0,0) && m.Completed==2,"double");
            Check(!m.Deploy() && Snap(mast) && m.Deploy() && !m.Deploy() && m.Completed==3,"solar");
            Check(!m.Wire(-1,-1) && m.Wire(1,1) && !m.Wire(1,1) && !m.Wire(0,1) && m.Circuits==2 &&
                  m.Wire(0,0) && m.Completed==4,"circuit");
            m.Tune(-500);Check(!m.Connect() && m.Bearing==-90,"limit");
            m.Tune(125);Check(m.Connect() && !m.Connect() && m.Completed==5,"radio");
            Check(!Snap(fuse) && !m.Remove(0) && m.Remove(1) && !m.Remove(1),"diagnosis");
            m.Blocked=true;Check(!Snap(fuse),"pause");m.Blocked=false;
            Check(Snap(fuse) && m.Completed==6 && !m.Dock(),"repair");
            Check(Snap(ship) && !Snap(ship) && m.Dock() && !m.Dock() && m.Completed==7,"ship");
            Check(m.Welcome() && !m.Welcome() && m.Completed==8,"crew");
        }
        Debug.Log("[FirstCrew] PASS scene wiring, XR, 2 x 8 steps, wrong inputs, pause, replay");
    }
}
