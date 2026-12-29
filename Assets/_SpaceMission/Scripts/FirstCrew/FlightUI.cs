using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.InputSystem;
using static UnityEngine.Mathf;

namespace FirstCrew
{
    public sealed partial class FirstCrewGame
    {
        static Color Ink(int rgb,float a=1)=>new Color32((byte)(rgb>>16),(byte)(rgb>>8),(byte)rgb,(byte)(a*255));
        static readonly Color White=Ink(0xf5f9ff), Muted=Ink(0xb6c9e2), Ice=Ink(0x63daff),
            Fire=Ink(0xffaa54), Navy=Ink(0x091426), Panel=Ink(0x101d34,.97f), Slate=Ink(0x243b59),
            Mint=Ink(0x6ef1c2), Rose=Ink(0xff8584);
        static readonly string[] Titles={
            "Посадка ядра","Жилой отсек","Солнечные панели","Подача энергии",
            "Настройка связи","Ремонт блока","Стыковка корабля","Приём экипажа","Экипаж на борту"
        };
        static readonly string[] Hints={
            "Держите в кадре край стола и детали с рисунком.",
            "Зажмите карточку отсека. Ведите палец к кольцу.",
            "Установите мачту и разверните оба крыла.",
            "Начните слева. Найдите такую же букву справа.",
            "Ведите по шкале вправо до зелёной зоны.",
            "Снимите мигающий блок и вставьте запасной.",
            "Перетащите корабль к кольцу и закройте шлюз.",
            "Корабль пристыкован. Впустите экипаж.",
            "Первый экипаж прибыл на станцию."
        };

        readonly List<Image> images=new();
        readonly List<Text> labels=new();
        RectTransform canvas;
        Sprite round;
        int ni,nt,order;
        float scale,W,H;
        bool wide;
        Rect safe;
        Vector2 cursor,start;
        bool down,held,up,previousDown,suppress;
        System.Action next;
        int selected=-1, turns, cable=-1;
        bool moving,tuning,orbiting;
        float lastX;
        int movingId=-1;
        float angleOff,dist;
        bool fits;
        float cardX,cardW,cardY;
        Vector2 target;

        void InitUI()
        {
            if(!face || !face.HasCharacter('Я'))face=Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            var ui=new GameObject("Flight console",typeof(RectTransform),typeof(Canvas));
            ui.GetComponent<Canvas>().renderMode=RenderMode.ScreenSpaceOverlay;
            canvas=ui.GetComponent<RectTransform>();
            var texture=new Texture2D(64,64,TextureFormat.RGBA32,false);
            for(int y=0;y<64;y++)for(int x=0;x<64;x++)
            {
                float d=Vector2.Distance(new Vector2(x,y),new Vector2(31.5f,31.5f));
                texture.SetPixel(x,y,new Color(1,1,1,Clamp01(31.5f-d)));
            }
            texture.Apply(false,true);texture.wrapMode=TextureWrapMode.Clamp;
            round=Sprite.Create(texture,new Rect(0,0,64,64),Vector2.one*.5f,100,0,SpriteMeshType.FullRect,new Vector4(31,31,31,31));
            owned.Add(round); owned.Add(texture);
        }
        void Layout()
        {
            var area=Screen.safeArea;
            if(area.width<1 || area.height<1)area=new Rect(0,0,Screen.width,Screen.height);
            if(area!=safe){CancelInput(); safe=area;}
            wide=safe.width>safe.height*1.14f;
            scale=wide?Min(safe.height/436,safe.width/728):Min(safe.width/420,safe.height/704);
            W=safe.width/scale; H=safe.height/scale;
            ni=nt=order=0;
            cardW=wide?300:Min(W-28,460);
            cardX=wide?W-cardW-14:(W-cardW)/2;
        }
        Vector2 FromScreen(Vector2 p)=>new((p.x-safe.x)/scale,(safe.yMax-p.y)/scale);
        Vector2 ToScreen(Vector2 p)=>new(safe.x+p.x*scale,safe.yMax-p.y*scale);
        void SetRect(Graphic g,Rect r,Color color,float rotation=0)
        {
            var t=g.rectTransform;
            if(!g.enabled)g.enabled=true;
            if(t.GetSiblingIndex()!=order)t.SetSiblingIndex(order);
            order++;
            var pos=ToScreen(r.center)-Vector2.up*Screen.height;
            if(t.anchoredPosition!=pos)t.anchoredPosition=pos;
            if(t.sizeDelta!=r.size*scale)t.sizeDelta=r.size*scale;
            var q=Quaternion.Euler(0,0,-rotation);
            if(t.localRotation!=q)t.localRotation=q;
            g.color=color;
        }
        T Make<T>() where T:Graphic
        {
            var t=new GameObject(typeof(T).Name,typeof(RectTransform)).GetComponent<RectTransform>();
            t.SetParent(canvas,false);
            t.anchorMin=t.anchorMax=new Vector2(0,1);
            var g=t.gameObject.AddComponent<T>();g.raycastTarget=false;return g;
        }
        void Box(Rect r,Color color,float radius=0,float angle=0)
        {
            if(ni==images.Count)images.Add(Make<Image>());
            var g=images[ni++];
            g.sprite=radius>0?round:null;
            g.type=radius>0?Image.Type.Sliced:Image.Type.Simple;
            if(radius>0)g.pixelsPerUnitMultiplier=31/(radius*scale);
            SetRect(g,r,color,angle);
        }
        void Dot(Vector2 p,float radius,Color color)=>Box(new Rect(p.x-radius,p.y-radius,radius*2,radius*2),color,radius);
        void Line(Vector2 a,Vector2 b,float thickness,Color c)
        {
            Vector2 d=b-a,m=(a+b)*.5f;
            Box(new Rect(m.x-d.magnitude*.5f,m.y-thickness*.5f,d.magnitude,thickness),c,0,Atan2(d.y,d.x)*Rad2Deg);
        }
        void Label(Rect r,string value,int size,Color color,bool bold=false,TextAnchor anchor=TextAnchor.MiddleCenter)
        {
            if(nt==labels.Count)
            {
                var t=Make<Text>();t.font=face;t.supportRichText=false;t.resizeTextForBestFit=true;
                t.verticalOverflow=VerticalWrapMode.Truncate;t.horizontalOverflow=HorizontalWrapMode.Wrap;
                labels.Add(t);
            }
            var g=labels[nt++];
            int n=RoundToInt(size*scale);
            g.fontSize=n;g.resizeTextMaxSize=n;g.resizeTextMinSize=Max(7,RoundToInt(n*.72f));
            g.fontStyle=bold?FontStyle.Bold:FontStyle.Normal;g.alignment=anchor;g.text=value;
            SetRect(g,r,color);
        }
        void Button(Rect r,string label,System.Action action,bool main=false,bool enabled=true)
        {
            bool pressed=held && r.Contains(start) && r.Contains(cursor);
            var c=enabled?(main?Fire:Slate):Ink(0x1e3048);
            Box(r,pressed?Color.Lerp(c,White,.19f):c,13);
            Label(new Rect(r.x+5,r.y+2,r.width-10,r.height-4),label,17,enabled?(main?Navy:White):Muted,true);
            if(enabled && up && r.Contains(start) && r.Contains(cursor) && !moving && !tuning && cable<0 && !orbiting)
                next=action;
        }
        void FinishFrame()
        {
            for(int i=ni;i<images.Count;i++)images[i].enabled=false;
            for(int i=nt;i<labels.Count;i++)labels[i].enabled=false;
            if(next!=null){var action=next;next=null;Sound(0);idle=0;action();}
            if(up)CancelInput();
        }
        void ReadPointer()
        {
            bool now=false;
            Vector2 pixel=default;
            var screen=Touchscreen.current;
            if(screen!=null && (screen.primaryTouch.press.isPressed || screen.primaryTouch.press.wasReleasedThisFrame))
            {
                var t=screen.primaryTouch;
                pixel=t.position.ReadValue();
                now=t.press.isPressed;
                if(t.phase.ReadValue()==UnityEngine.InputSystem.TouchPhase.Canceled)suppress=true;
                foreach(var other in screen.touches)
                    if(other.press.isPressed && other.touchId.ReadValue()!=t.touchId.ReadValue())suppress=true;
            }
            else if(Mouse.current!=null)
            {
                pixel=Mouse.current.position.ReadValue();now=Mouse.current.leftButton.isPressed;
            }
            cursor=FromScreen(pixel); down=now&&!previousDown; up=!now&&previousDown;
            previousDown=held=now;
            if(suppress){CancelInput();down=up=held=false;if(!now)suppress=false;return;}
            if(down){start=cursor;idle=0;lastX=cursor.x;}
            if(Keyboard.current!=null && Keyboard.current.escapeKey.wasPressedThisFrame)
            {
                if(page==Page.Play)Go(Page.Pause);
                else if(page==Page.Pause)Go(Page.Play);
                else if(page!=Page.Home)Home();
                else Application.Quit();
            }
        }
        void CancelInput()
        {
            if(movingId>=0)RestorePiece(movingId);
            movingId=cable=-1;moving=tuning=orbiting=false;
            if(held)suppress=true;
        }
        void RestorePiece(int index)
        {
            var model=station.Modules[index].Model;
            model.localPosition=station.Ports[index].LocalCenter;
            model.localRotation=Quaternion.identity;
        }
        void Draw()
        {
            if(page==Page.Home)DrawHome();
            else if(page==Page.Play)DrawFlight();
            else if(page==Page.Result)DrawResult();
            else DrawDialog();
        }
        void Badge(float x,float y)
        {
            var m=new Vector2(x,y);
            Dot(m,19,Ice);Dot(m,17,Navy);Dot(m,8,Fire);
            Line(m+new Vector2(-23,10),m+new Vector2(22,-10),2,White);
            Dot(m+new Vector2(16,-7),3,White);
            Label(new Rect(x+31,y-13,184,26),"S P A C E   M I S S I O N",14,White,true,TextAnchor.MiddleLeft);
        }
        void DrawHome()
        {
            float x=wide?24:(W-Min(W-40,460))/2, y=wide?32:34;
            Badge(x+22,y);
            Label(new Rect(x,y+47,360,24),"ОРБИТАЛЬНАЯ ПРОГРАММА   /   2045",14,Ice,true,TextAnchor.MiddleLeft);
            Label(new Rect(x,y+73,Min(W-2*x,440),65),"Первый экипаж",44,White,true,TextAnchor.MiddleLeft);
            float a=wide?cardX:x,b=wide?cardW:Min(W-40,460), bottom=wide?H*.5f-112:H-246;
            Box(new Rect(a-4,bottom-10,b+8,236),Panel,22);
            Label(new Rect(a+15,bottom+1,b-30,55),"Подготовьте станцию к прилёту экипажа.\n8 заданий за 3–7 минут",17,White);
#if UNITY_ANDROID && !UNITY_EDITOR
            Button(new Rect(a+10,bottom+65,b-20,58),"Начать в AR",RequestAR,true);
            Button(new Rect(a+10,bottom+133,(b-30)*.57f,50),"Тренировка",()=>Begin(true));
#else
            Button(new Rect(a+10,bottom+65,b-20,58),"Начать тренировку",()=>Begin(true),true);
            Button(new Rect(a+10,bottom+133,(b-30)*.57f,50),muted?"Звук выкл.":"Звук вкл.",()=>muted=!muted);
#endif
            Button(new Rect(a+20+(b-30)*.57f,bottom+133,(b-30)*.43f,50),"Как играть",()=>Go(Page.Help));
            Label(new Rect(a,bottom+186,b,33),"Для размещения на столе нужна камера",13,Muted);
        }
        void DrawDialog()
        {
            Box(new Rect(-W,-H,3*W,3*H),Ink(0x030916,.68f));
            float b=Min(384,W-30),a=(W-b)/2,y=H/2-202;
            Box(new Rect(a,y,b,404),Panel,23);
            a+=18;b-=36;
            Label(new Rect(a,y+19,b,42),page switch{
                Page.Help=>"Как играть", Page.Pause=>"Пауза",Page.Permission=>"Доступ к камере",_=>"Сначала?"},27,White,true);
            if(page==Page.Pause)
            {
                Button(new Rect(a,y+74,b,53),"Продолжить",()=>Go(Page.Play),true);
                Button(new Rect(a,y+138,b/2-4,50),muted?"Звук выкл.":"Звук вкл.",()=>muted=!muted);
                Button(new Rect(a+b/2+4,y+138,b/2-4,50),haptics?"Вибро вкл.":"Вибро выкл.",()=>haptics=!haptics);
                Button(new Rect(a,y+201,b,50),training?"Вернуть ракурс":"Привязать заново",()=>{
                    if(training){yaw=0;Go(Page.Play);}else Reposition();});
                Button(new Rect(a,y+264,b,50),"Начать сначала",()=>Go(Page.Restart));
                Button(new Rect(a,y+327,b,50),"На главную",Home);
                return;
            }
            if(page==Page.Restart)
            {
                Label(new Rect(a,y+82,b,110),"Все модули будут сняты.\nПрогресс миссии сбросится.",19,Muted);
                Button(new Rect(a,y+220,b,56),"Начать сначала",()=>Begin(training),true);
                Button(new Rect(a,y+294,b,56),"Отмена",()=>Go(Page.Pause));
                return;
            }
            if(page==Page.Permission)
            {
                Label(new Rect(a,y+66,b,101),"Камера нужна для поиска стола. Разрешите доступ в настройках или пройдите тренировку без камеры.",18,Muted);
                Button(new Rect(a,y+184,b,54),"Повторить",RequestAR,true);
                Button(new Rect(a,y+249,b,54),"Настройки",OpenSettings);
                Button(new Rect(a,y+314,b,54),"Назад",Home);
                return;
            }
            string[] lines={"Покажите край стола. Ведите телефон вбок, пока не появится сетка.",
                "Проверьте границы и закрепите ядро. В тренировке стол уже готов.",
                "Тяните деталь с нижней панели к кольцу. Отпустите на зелёной метке.",
                "Следуйте подсказкам. Через паузу можно сменить место установки."};
            for(int i=0;i<4;i++){
                Dot(new Vector2(a+16,y+99+i*63),15,Slate);
                Label(new Rect(a,y+82+i*63,32,34),(i+1).ToString(),16,Ice,true);
                Label(new Rect(a+45,y+68+i*63,b-45,62),lines[i],16,White,false,TextAnchor.MiddleLeft);
            }
            Button(new Rect(a,y+332,b,53),"Понятно",Home,true);
        }
        void DrawResult()
        {
            float x=cardX,y=wide?H/2-131:H-282,b=cardW;
            Box(new Rect(x,y,b,264),Panel,23);
            Label(new Rect(x,y+12,b,32),"МИССИЯ ВЫПОЛНЕНА    /    8 ИЗ 8",14,Mint,true);
            Label(new Rect(x,y+42,b,42),"Экипаж на борту",27,White,true);
            Label(new Rect(x+10,y+88,b-20,58),"«Спасибо, инженер! Все системы в норме».\nВремя   "+TimeLabel,17,Muted);
            Button(new Rect(x+14,y+151,b-28,50),"Повторить",()=>Begin(training),true);
            Button(new Rect(x+14,y+209,b-28,48),"На главную",Home);
        }
        string TimeLabel=>$"{(int)elapsed/60:00}:{(int)elapsed%60:00}";
    }
}
