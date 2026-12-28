using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.XR.ARFoundation;
using UnityEngine.XR.ARSubsystems;
using static UnityEngine.Mathf;
#if UNITY_ANDROID
using UnityEngine.Android;
#endif

namespace FirstCrew
{
    public sealed partial class FirstCrewGame : MonoBehaviour
    {
        [SerializeField] ARSession session;
        [SerializeField] GameObject rigPrefab, pilotPrefab;
        [SerializeField] Shader hullShader, skyShader;
        [SerializeField] Font face;

        enum Page { Home, Help, Permission, Play, Pause, Restart, Result }
        Page page;
        MissionController mission = new();
        Station station;
        GameObject rig;
        Camera studio, ar;
        ARPlaneManager planes;
        ARAnchorManager anchors;
        ARRaycastManager rays;
        ARCameraManager feed;
        ARAnchor anchor;
        ARPlane plane;
        readonly List<ARRaycastHit> hits = new();
        readonly SurfaceHistory history = new();
        readonly List<Object> owned = new();
        float elapsed, idle, opening, celebration, yaw, size=.62f, lost, stable, frameAt=-10, pollAt;
        bool training, reposition, valid, muted, haptics=true, cameraPending;
        Vector3 previous;
        bool havePose;
        string scanHelp, info;
        float infoLeft;
        bool wrong;
        Camera View => training ? studio : ar;
        bool Scanning => !training && (mission.Completed==0 || reposition);
        bool Clear => !mission.Blocked && page==Page.Play && celebration<=0;
        float Clock => Time.unscaledTime;
        AudioSource speaker;
        readonly AudioClip[] sounds=new AudioClip[6];

        void Start()
        {
            Application.targetFrameRate=60;
            Screen.sleepTimeout=SleepTimeout.NeverSleep;
#if UNITY_ANDROID && !UNITY_EDITOR
            Screen.autorotateToPortraitUpsideDown=false;
            Screen.orientation=ScreenOrientation.AutoRotation;
#endif
            studio=new GameObject("Orbital camera",typeof(Camera),typeof(AudioListener)).GetComponent<Camera>();
            studio.clearFlags=CameraClearFlags.SolidColor;
            studio.backgroundColor=new Color(.025f,.055f,.12f);
            studio.nearClipPlane=.02f;
            studio.farClipPlane=50;
            var sky=GameObject.CreatePrimitive(PrimitiveType.Quad);
            Destroy(sky.GetComponent<Collider>());
            sky.transform.SetParent(studio.transform,false);
            sky.transform.localPosition=Vector3.forward*24;
            var skyMat=new Material(skyShader); owned.Add(skyMat);
            sky.GetComponent<Renderer>().sharedMaterial=skyMat;
            backdrop=sky.transform;
            var mat=new Material(hullShader); owned.Add(mat);
            station=new Station(mat,pilotPrefab,owned);
            InitUI();
            InitAudio();
            Home();
        }

        Transform backdrop;
        void InitAudio()
        {
            speaker=gameObject.AddComponent<AudioSource>(); speaker.playOnAwake=false;
            // Short non-musical latch clicks, error buzz and rising confirmation tones.
            for(int j=0;j<sounds.Length;j++)
            {
                const int rate=24000;
                float length=new float[]{.07f,.18f,.12f,.4f,.24f,.62f}[j];
                float f=new float[]{760,128,470,235,960,420}[j];
                var data=new float[(int)(rate*length)];
                var rng=new System.Random(227+j);
                for(int i=0;i<data.Length;i++)
                {
                    float t=(float)i/rate, u=t/length;
                    float a=Sin(2*PI*t*f*(1+(j==1?-.22f:.41f)*u));
                    float click=(float)(rng.NextDouble()*2-1)*Exp(-t*85);
                    data[i]=(.26f*a+.19f*click)*Min(1,t*1200)*Pow(1-u,2);
                }
                var clip=AudioClip.Create("Console "+j,data.Length,1,rate,false);
                clip.SetData(data,0); sounds[j]=clip; owned.Add(clip);
            }
        }
        void Sound(int id)
        {
            if(!muted) speaker.PlayOneShot(sounds[id]);
#if UNITY_ANDROID && !UNITY_EDITOR
            if(haptics && (id==3 || id==5)) Handheld.Vibrate();
#endif
        }
        void Say(string text,bool error=false)
        {
            info=text; infoLeft=error?2.3f:1.55f; wrong=error;
            Sound(error?1:2);
        }
        void Advance(string text)
        {
            idle=0; turns=0; selected=-1; info=text; infoLeft=1.65f; wrong=false;
            Sound(mission.Completed==8?5:3);
            Debug.Log($"[FirstCrew] completed={mission.Completed} time={elapsed:F1} practice={training}");
            if(mission.Task==TaskId.Complete) celebration=2.8f;
        }
        void Go(Page next)
        {
            CancelInput(); page=next; infoLeft=0; idle=0;
        }
        void Home()
        {
            Release();
            if(rig)rig.SetActive(false);
            session.gameObject.SetActive(false);
            studio.gameObject.SetActive(true);
            training=true; reposition=false; celebration=0; cameraPending=false;
            Go(Page.Home);
        }
        void RequestAR()
        {
            if(cameraPending)return;
#if UNITY_ANDROID && !UNITY_EDITOR
            if(!Permission.HasUserAuthorizedPermission(Permission.Camera))
            {
                Go(Page.Permission); cameraPending=true;
                var callbacks=new PermissionCallbacks();
                callbacks.PermissionGranted+=_=>{ if(page==Page.Permission) Begin(false); };
                callbacks.PermissionDenied+=_=>cameraPending=false;
                Permission.RequestUserPermission(Permission.Camera,callbacks);
                return;
            }
            Begin(false);
#else
            Begin(true);
#endif
        }
        void OpenSettings()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            using var player=new AndroidJavaClass("com.unity3d.player.UnityPlayer");
            using var activity=player.GetStatic<AndroidJavaObject>("currentActivity");
            using var uri=new AndroidJavaClass("android.net.Uri");
            using var target=uri.CallStatic<AndroidJavaObject>("parse","package:"+Application.identifier);
            using var intent=new AndroidJavaObject("android.content.Intent","android.settings.APPLICATION_DETAILS_SETTINGS",target);
            activity.Call("startActivity",intent);
#endif
        }
        void CreateRig()
        {
            if(rig)return;
            rig=new GameObject("Mission AR");
            rig.SetActive(false);
            var origin=Instantiate(rigPrefab,rig.transform);
            foreach(var t in origin.GetComponentsInChildren<Transform>(true))
                if(t.name.Contains("Screen Space Ray Interactor"))t.gameObject.SetActive(false);
            planes=origin.GetComponent<ARPlaneManager>();
            // No renderer on detected planes. Only the candidate landing grid is visible.
            planes.planePrefab=null;
            planes.requestedDetectionMode=PlaneDetectionMode.Horizontal;
            rays=origin.GetComponent<ARRaycastManager>();
            anchors=origin.AddComponent<ARAnchorManager>();
            ar=origin.GetComponentInChildren<Camera>(true);
            ar.nearClipPlane=.02f;
            feed=ar.GetComponent<ARCameraManager>();
            feed.frameReceived+=OnFrame;
        }
        void OnFrame(ARCameraFrameEventArgs f)=>frameAt=Clock;
        void Release()
        {
            station.Root.SetParent(null,false);
            if(anchor)Destroy(anchor.gameObject);
            anchor=null; plane=null; history.Reset(); valid=false; stable=lost=pollAt=0; havePose=false;
        }
        void Begin(bool simulation)
        {
            Release();
            cameraPending=false; training=simulation;
            mission=new MissionController();
            elapsed=opening=celebration=yaw=0; reposition=false; turns=0; selected=-1;
            foreach(var p in station.Ports)p.Reset();
            for(int i=0;i<4;i++)RestorePiece(i);
            Go(Page.Play);
            studio.gameObject.SetActive(training);
            if(!training)
            {
                CreateRig();
                session.gameObject.SetActive(true);
                rig.SetActive(true);
                frameAt=-10;
                scanHelp="Покажите стол и его край";
            }
            else
            {
                if(rig)rig.SetActive(false);
                session.gameObject.SetActive(false);
            }
            Debug.Log($"[FirstCrew] begin practice={training}");
        }

        void Reposition()
        {
            Release();
            reposition=mission.Completed>0;
            Go(Page.Play);
            scanHelp="Покажите новый участок стола";
            if(session.enabled)session.Reset();
        }

        void Tracking(float dt)
        {
            if(training){mission.Blocked=page!=Page.Play;return;}
            bool running=ARSession.state==ARSessionState.SessionTracking && Clock-frameAt<.48f;
            Vector3 eye=ar.transform.position;
            bool jump=running && havePose && SurfaceHistory.PoseJump(dt,Vector3.Distance(previous,eye));
            previous=eye; havePose=running;
            if(jump){history.Reset();valid=false;Debug.LogWarning("[FirstCrew] pose jump");}
            bool visible=running && !jump && (Scanning || (anchor && anchor.trackingState==TrackingState.Tracking));
            stable=visible?stable+dt:0;
            bool ready=stable>.4f;
            lost=ready?0:lost+dt;
            mission.Blocked=!ready || page!=Page.Play;
            if(!ready)
            {
                // Cancel world gestures only. Leave pause and rebind controls operable during a tracking outage.
                if(moving || tuning || orbiting || cable>=0)CancelInput();
                valid=false;
                scanHelp=ARSession.state==ARSessionState.Unsupported?"AR недоступна на этом устройстве":
                    Scanning?"Медленно покажите стол и его край":"Верните станцию в кадр";
            }
            else if(Scanning && page==Page.Play && Clock>=pollAt)
            {
                pollAt=Clock+.085f;
                Scan(eye);
            }
        }

        void Scan(Vector3 eye)
        {
            valid=false;
            scanHelp="Наведите центр экрана на стол";
            if(!rays.Raycast(ar.pixelRect.center,hits,TrackableType.PlaneWithinPolygon))return;
            foreach(var hit in hits)
            {
                if(hit.trackable is not ARPlane p || p.alignment!=PlaneAlignment.HorizontalUp ||
                    p.trackingState!=TrackingState.Tracking)continue;
                Vector3 pos=hit.pose.position;
                float height=eye.y-pos.y;
                if(height<.18f || height>1.10f)
                { scanHelp=height<.18f?"Поднимите телефон повыше":"Виден пол? Подойдите ближе к столу";return; }
                while(plane && plane.subsumedBy)plane=plane.subsumedBy;
                bool steady=history.Observe(p==plane,Clock,eye,pos.y);
                plane=p;
                if(!steady)
                {
                    scanHelp=history.Travel<.07f?"Сместите телефон вбок на 7–15 см":"Удерживайте прицел на столе";
                    return;
                }
                var f=Vector3.ProjectOnPlane(ar.transform.forward,Vector3.up);
                if(f.sqrMagnitude<.025f) f=Vector3.ProjectOnPlane(ar.transform.up,Vector3.up);
                var rotation=Quaternion.LookRotation(f);
                station.Root.SetPositionAndRotation(pos,rotation);
                station.Root.localScale=Vector3.one*(size/6.4f);
                valid=ContainsCore(p,pos);
                scanHelp=valid?"Проверьте границы сетки на столе":"Покажите больше поверхности вокруг центра";
                return;
            }
        }

        static bool ContainsCore(ARPlane p,Vector3 world)
        {
            var poly=p.boundary;
            if(!poly.IsCreated || poly.Length<3)return false;
            var pt=p.transform.InverseTransformPoint(world);
            int winding=0;
            for(int i=0;i<poly.Length;i++)
                if(!SurfaceFootprint.InsideEdge(poly[i],poly[(i+1)%poly.Length],new Vector2(pt.x,pt.z),
                    Vector2.right*.065f,Vector2.up*.065f,ref winding))return false;
            return winding!=0;
        }

        void Place()
        {
            if(!Clear)return;
            if(!training)
            {
                if(!valid || !plane || !anchors || anchors.subsystem?.running!=true ||
                    !rays.Raycast(ar.WorldToScreenPoint(station.Root.position),hits,TrackableType.PlaneWithinPolygon) ||
                    hits.Count==0 || hits[0].trackable!=plane || Vector3.Distance(hits[0].pose.position,station.Root.position)>.015f)
                {Say("Удерживайте центр на той же поверхности",true);return;}
                anchor=anchors.AttachAnchor(plane,new Pose(station.Root.position,station.Root.rotation));
                if(!anchor){Say("Не удалось закрепить. Повторите",true);return;}
                station.Root.SetParent(anchor.transform,false);
                station.Root.SetLocalPositionAndRotation(Vector3.zero,Quaternion.identity);
                Debug.Log($"[FirstCrew] anchor={anchor.trackableId} size={size:F2}");
            }
            if(reposition){reposition=false;Say("Станция на новом месте");}
            else if(mission.PlaceCore())Advance("Ядро закреплено");
        }

        void OnApplicationPause(bool paused)
        {
            if(!paused && page==Page.Permission)cameraPending=false;
            if(paused && page==Page.Play){Go(Page.Pause);stable=0;havePose=false;}
        }
        void OnDestroy()
        {
            ReleaseCounters();
            if(feed)feed.frameReceived-=OnFrame;
            foreach(var item in owned)if(item)Destroy(item);
        }

        void StudioPose(bool title)
        {
            float aspect=studio.aspect;
            studio.fieldOfView=39;
            float radius=Max(1.05f,.98f/aspect);
            var at=new Vector3(0,.085f,0);
            studio.transform.position=at+new Vector3(0,.49f,-.872f)*radius;
            studio.transform.LookAt(at);
            float h=48*Tan(studio.fieldOfView*Deg2Rad*.5f);
            backdrop.localScale=new Vector3(h*aspect,h,1)*1.01f;
            var offset=wide?-.20f:0;
            station.Root.position=studio.transform.right*(offset*radius*aspect*.71f);
            station.Root.rotation=Quaternion.Euler(0,title?Sin(Clock*.32f)*24-17:yaw,0);
            station.Root.localScale=Vector3.one*(wide?.076f:.09f);
        }

        void Update()
        {
            float dt=Time.unscaledDeltaTime;
            Layout();
            bool title=page==Page.Home || page==Page.Help || page==Page.Permission;
            if(training)StudioPose(title);
            if(!title)Tracking(dt);
            SampleRuntime(dt);
            if(page==Page.Play)
            {
                if(celebration>0)
                {
                    if(!mission.Blocked)celebration-=dt;
                    if(celebration<=0)Go(Page.Result);
                }
                else
                {
                    if(!mission.Blocked || Scanning)elapsed+=dt;
                    if(!mission.Blocked && !held)idle+=dt;
                    infoLeft-=dt;
                    if(mission.Completed>=3 && !mission.Blocked) opening=MoveTowards(opening,1,dt*.72f);
                }
            }
            bool visible=training || (Scanning?valid:stable>.4f);
            station.Root.gameObject.SetActive(visible);
            station.Display(mission,title,!title && (Scanning || mission.Completed==0),title?1:SmoothStep(0,1,opening));
            if(celebration>0)
            {
                station.Sparks.gameObject.SetActive(true);
                station.Sparks.localScale=Vector3.one*(1.1f+.24f*Sin(Clock*5));
                station.Sparks.localRotation=Quaternion.Euler(0,0,Clock*16);
            }
            ReadPointer();
            Draw();
            FinishFrame();
        }
    }
}
