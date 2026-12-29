using System.Collections.Generic;
using UnityEngine;
using static UnityEngine.Mathf;

namespace FirstCrew
{
    // Bake static pieces together, keeping moving hinges and interactive pieces independent.
    internal sealed class Workshop
    {
        readonly List<Vector3> v = new(), normals = new();
        readonly List<int> triangles = new();
        readonly List<Color32> colors = new();
        readonly Material mat;
        readonly List<Object> owned;
        public Workshop(Material material,List<Object> resources) { mat=material; owned=resources; }

        void Face(Vector3 a,Vector3 b,Vector3 c,Vector3 d,int rgb,bool lit)
        {
            int n=v.Count;
            Vector3 norm=Vector3.Cross(b-a,c-a).normalized;
            var tint=new Color32((byte)(rgb>>16),(byte)(rgb>>8),(byte)rgb,(byte)(lit?255:0));
            v.Add(a); v.Add(b); v.Add(c); v.Add(d);
            for(int i=0;i<4;i++){normals.Add(norm); colors.Add(tint);}
            triangles.Add(n);triangles.Add(n+1);triangles.Add(n+2);
            if(a!=d){triangles.Add(n);triangles.Add(n+2);triangles.Add(n+3);}
        }
        public void Box(float x,float y,float z,float w,float h,float depth,int color,bool lit=true,float roll=0)
        {
            var rot=Quaternion.Euler(0,0,roll);
            Vector3 P(int i,int j,int k)=>new Vector3(x,y,z)+rot*new Vector3(i*w,j*h,k*depth)*.5f;
            for(int s=-1;s<=1;s+=2)
            {
                Face(P(s,-1,-s),P(s,1,-s),P(s,1,s),P(s,-1,s),color,lit);
                Face(P(-s,s,-1),P(-s,s,1),P(s,s,1),P(s,s,-1),color,lit);
                Face(P(-s,-1,s),P(s,-1,s),P(s,1,s),P(-s,1,s),color,lit);
            }
        }
        public void Tube(Vector3 centre,Vector3 axis,float length,float r,float end,int color,int sides=12)
        {
            var rot=Quaternion.FromToRotation(Vector3.up,axis);
            Vector3 a=centre-axis.normalized*length*.5f,b=centre+axis.normalized*length*.5f;
            Vector3 Dir(int i)=>rot*new Vector3(Cos(i*2*PI/sides),0,Sin(i*2*PI/sides));
            for(int i=0;i<sides;i++)
            {
                var p=Dir(i); var q=Dir(i+1);
                Face(a+p*r,b+p*end,b+q*end,a+q*r,color,true);
                Face(a,a+p*r,a+q*r,a,color,true);
                Face(b,b+q*end,b+p*end,b,color,true);
            }
        }
        public Transform Part(Transform parent,string name,Vector3 pos=default)
        {
            var t=new GameObject(name).transform;
            t.SetParent(parent,false); t.localPosition=pos;
            if(v.Count==0) return t;
            var m=new Mesh {name=name};
            m.SetVertices(v); m.SetNormals(normals); m.SetColors(colors); m.SetTriangles(triangles,0);
            owned.Add(m);
            t.gameObject.AddComponent<MeshFilter>().sharedMesh=m;
            var renderer=t.gameObject.AddComponent<MeshRenderer>();
            renderer.sharedMaterial=mat;
            renderer.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows=false;
            v.Clear(); normals.Clear(); colors.Clear(); triangles.Clear();
            return t;
        }
    }

    internal sealed class Station
    {
        const int Snow=0xeff4fa, Grey=0x9baec9, Dark=0x20334d, Navy=0x112337,
            Copper=0xff8b34, Cyan=0x56e4ff, Blue=0x2354aa, Gold=0xffbf53;
        public readonly Transform Root, Grid, Core, Pilot, Dish, Fault, Lamps, Door, Sparks;
        public readonly Transform[] Wings=new Transform[2];
        public readonly SnapPoint[] Ports={
            new(Connector.Cabin,new Vector3(-.79f,.69f,0),Vector3.left),
            new(Connector.Mast,new Vector3(0,.8f,.53f),Vector3.forward),
            new(Connector.Fuse,new Vector3(0,.49f,-.55f),Vector3.back),
            new(Connector.Airlock,new Vector3(.79f,.69f,0),Vector3.right)
        };
        public readonly ModuleDefinition[] Modules=new ModuleDefinition[4];
        readonly Workshop w;
        void Axle(float x,float r,float length,int c,float y=0,float z=0) =>
            w.Tube(new Vector3(x,y,z),Vector3.right,length,r,r,c);

        public Station(Material mat, GameObject pilot, List<Object> resources)
        {
            w=new Workshop(mat,resources);
            Root=w.Part(null,"StationRoot");
            for(int i=-4;i<=4;i++)
            {
                w.Box(i*.8f,.008f,0,.012f,.012f,3.2f,0x39859b,false);
                if(Abs(i)<=2) w.Box(0,.008f,i*.8f,6.4f,.012f,.012f,0x39859b,false);
            }
            foreach(int side in new[]{-1,1})
            foreach(int end in new[]{-1,1})
            {
                w.Box(side*3.01f,.018f,end*1.6f,.4f,.025f,.05f,Cyan,false);
                w.Box(side*3.2f,.018f,end*1.41f,.05f,.025f,.4f,Cyan,false);
            }
            Grid=w.Part(Root,"Landing grid");
            w.Tube(new Vector3(0,.08f,0),Vector3.up,.15f,.78f,.67f,Dark);
            w.Tube(new Vector3(0,.17f,0),Vector3.up,.06f,.67f,.62f,Copper);
            Axle(0,.58f,1.05f,Snow,.69f);
            foreach(int s in new[]{-1,1})
            {
                Axle(.52f*s,.603f,.1f,Grey,.69f);
                Axle(.61f*s,.465f,.15f,Dark,.69f);
                Axle(.72f*s,.43f,.14f,Copper,.69f);
                Axle(.78f*s,.36f,.026f,Navy,.69f);
                w.Box(s*.36f,.48f,-.49f,.21f,.32f,.19f,Dark);
                w.Box(s*.36f,.48f,-.594f,.135f,.21f,.03f,Cyan,false);
            }
            w.Box(0,.48f,-.505f,.32f,.38f,.11f,Navy);
            w.Box(0,.87f,-.54f,.83f,.204f,.11f,Navy);
            for(int i=-2;i<=2;i++) w.Box(i*.15f,.87f,-.602f,.104f,.108f,.025f,0x296c99);
            w.Tube(new Vector3(0,1.28f,0),Vector3.up,.18f,.32f,.26f,Dark);
            w.Tube(new Vector3(0,1.39f,0),Vector3.up,.065f,.24f,.24f,Gold);
            Core=w.Part(Root,"Command module");
            w.Tube(new Vector3(0,.12f,0),Vector3.up,.28f,.065f,.06f,Grey);
            var axis=new Vector3(0,.68f,-.73f).normalized;
            var hub=new Vector3(0,.39f,-.06f);
            w.Tube(hub,axis,.19f,.13f,.35f,Snow,16);
            w.Tube(hub+axis*.1f,axis,.017f,.31f,.314f,0x438bc5,16);
            w.Tube(hub+axis*.2f,axis,.24f,.025f,.028f,Dark);
            w.Tube(hub+axis*.32f,axis,.06f,.053f,.053f,Gold);
            Dish=w.Part(Core,"Antenna",new Vector3(0,1.41f,0));

            Axle(-.105f,.32f,.21f,Dark);
            Axle(-.235f,.49f,.12f,Copper);
            Axle(-.90f,.51f,1.25f,Snow);
            Axle(-1.54f,.49f,.13f,Grey);
            w.Tube(new Vector3(-1.72f,0,0),Vector3.left,.25f,.45f,.22f,Snow);
            Axle(-1.87f,.225f,.06f,Dark);
            for(int i=0;i<4;i++)
            {
                float x=-.49f-.267f*i;
                w.Box(x,.035f,-.494f,.21f,.215f,.077f,Dark);
                w.Box(x,.04f,-.536f,.143f,.145f,.02f,0x3081b2);
                w.Box(x,.51f,0,.18f,.04f,.35f,Grey);
            }
            w.Box(-1.04f,-.5f,0,.76f,.2f,.55f,Dark);
            w.Box(-1.04f,-.64f,0,1,.1f,.73f,Grey);
            Register(Connector.Cabin,"Жилой отсек");

            w.Box(0,.14f,.36f,.19f,.3f,.8f,Grey);
            w.Box(0,.33f,.7f,.32f,.75f,.33f,Snow);
            Axle(0,.22f,.93f,Dark,.63f,.7f);
            var solar=Register(Connector.Mast,"Солнечные панели");
            for(int i=0;i<2;i++)
            {
                int s=i==0?-1:1;
                w.Box(s*1.36f,0,0,2.73f,.87f,.07f,Grey);
                for(int j=0;j<10;j++)
                for(int k=0;k<3;k++)
                {
                    w.Box(s*(.16f+j*.267f),(k-1)*.264f,0,.247f,.243f,.09f,(j+k)%3==0?Blue:0x25448b);
                    w.Box(s*(.16f+j*.267f),(k-1)*.264f,0,.012f,.235f,.096f,0x4676bc);
                }
                for(int j=0;j<3;j++)w.Box(s*(.03f+j*1.329f),0,0,.041f,.92f,.11f,Gold);
                Wings[i]=w.Part(solar,"Wing "+i,new Vector3(s*.45f,.63f,.7f));
                Wings[i].localRotation=Quaternion.Euler(-24,0,0);
            }
            w.Box(0,0,-.074f,.306f,.32f,.16f,Dark);
            w.Box(0,0,-.161f,.212f,.24f,.02f,0x60ffb2,false);
            Register(Connector.Fuse,"Резервный блок");
            w.Box(0,0,-.07f,.306f,.32f,.15f,Dark);
            w.Box(0,0,-.16f,.22f,.244f,.03f,0xff4d3c,false);
            Fault=w.Part(Core,"Damaged converter",Ports[2].LocalCenter);

            Axle(.13f,.31f,.26f,Dark);
            w.Tube(new Vector3(.53f,0,0),Vector3.right,.61f,.28f,.49f,Snow);
            Axle(.87f,.49f,.12f,Copper);
            Axle(1.23f,.48f,.62f,Snow);
            Axle(1.56f,.445f,.12f,Dark);
            for(int i=-1;i<=1;i++)
            {
                w.Tube(new Vector3(1.74f,i*.232f,0),Vector3.right,.25f,.072f,.114f,Grey);
                Axle(1.88f,.09f,.035f,Navy,i*.232f);
                w.Box(1.16f+i*.174f,.08f,-.465f,.135f,.18f,.07f,Navy);
            }
            foreach(int s in new[]{-1,1})
            {
                w.Box(1.26f,-.14f,s*.8f,.48f,.065f,.89f,Dark);
                for(int i=0;i<4;i++)w.Box(1.26f,-.1f,s*(.5f+i*.205f),.43f,.03f,.183f,Blue);
            }
            var ship=Register(Connector.Airlock,"Корабль «Вега»");
            Axle(.135f,.347f,.17f,Gold);
            Door=w.Part(ship,"Docking collar");
            for(int i=0;i<4;i++)w.Box(-1.28f-.267f*i,.73f,-.55f,.13f,.13f,.02f,0xffde85,false);
            for(int i=-2;i<=2;i++)w.Box(i*.15f,.87f,-.62f,.107f,.11f,.025f,Cyan,false);
            Lamps=w.Part(Root,"Powered windows");
            Pilot=Object.Instantiate(pilot,Root).transform;
            Pilot.localRotation=Quaternion.Euler(0,180,0);
            var renderers=Pilot.GetComponentsInChildren<Renderer>();
            if(renderers.Length>0)
            {
                var bounds=renderers[0].bounds;
                foreach(var r in renderers) bounds.Encapsulate(r.bounds);
                float scale=.72f/Max(.001f,bounds.size.y);
                Pilot.localScale*=scale;
                Pilot.localPosition=new Vector3(-.86f,0,-.92f)-new Vector3(bounds.center.x,bounds.min.y,bounds.center.z)*scale;
            }
            for(int j=0;j<24;j++)
            {
                float a=PI*j/12;
                w.Box(Cos(a)*1.3f,Sin(a)*1.3f,0,.13f,.027f,.03f,j%2==0?Gold:Cyan,false,a*Rad2Deg);
            }
            Sparks=w.Part(Root,"Arrival",new Vector3(0,.8f,-.6f));
        }

        Transform Register(Connector id,string label)
        {
            var t=w.Part(Root,label,Ports[(int)id].LocalCenter);
            Modules[(int)id]=new ModuleDefinition(id,label,t);
            return t;
        }
        public void Display(MissionController state,bool showcase,bool grid,float opening)
        {
            int step=showcase?8:state.Completed;
            Grid.gameObject.SetActive(grid);
            Modules[0].Model.gameObject.SetActive(step>=2);
            Modules[1].Model.gameObject.SetActive(step>=3 || state.PanelsAttached);
            Modules[2].Model.gameObject.SetActive(step>=6);
            Modules[3].Model.gameObject.SetActive(step>=7 || state.Aligned);
            Door.gameObject.SetActive(step>=7);
            Lamps.gameObject.SetActive(step>=4);
            Fault.gameObject.SetActive(step==5 && !state.Removed);
            Pilot.gameObject.SetActive(step==8);
            Sparks.gameObject.SetActive(false);
            foreach(var wing in Wings) wing.localScale=new Vector3(Lerp(.08f,1,opening),1,1);
            Dish.localRotation=Quaternion.Euler(0,showcase?25:state.Bearing,0);
        }
    }
}
