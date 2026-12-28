using UnityEngine;
using static UnityEngine.Mathf;

namespace FirstCrew
{
    public sealed partial class FirstCrewGame
    {
        void DrawFlight()
        {
            float header=wide?W-cardW-40:Min(W-28,550), x=wide?14:(W-header)*.5f;
            Box(new Rect(x,12,header,103),Panel,18);
            Box(new Rect(x+12,27,42,42),Slate,12);
            Icon(mission.Completed,new Vector2(x+33,48),27,Ice);
            Label(new Rect(x+64,20,header-145,23),(training?"ТРЕНИРОВКА":"ПЕРВЫЙ ЭКИПАЖ")+"    /    "+TimeLabel,13,Ice,true,TextAnchor.MiddleLeft);
            Label(new Rect(x+64,43,header-145,37),Scanning&&reposition?"Новая привязка":Titles[mission.Completed],22,White,true,TextAnchor.MiddleLeft);
            Button(new Rect(x+header-71,24,57,51),"",()=>Go(Page.Pause));
            Icon(9,new Vector2(x+header-42,49),24,White);
            float bar=(header-85)/8;
            for(int i=0;i<8;i++)Box(new Rect(x+16+i*bar,92,bar-4,5),i<mission.Completed?Mint:i==mission.Completed?Fire:Slate,2);
            Label(new Rect(x+header-63,79,47,28),mission.Completed+"/8",15,White,true);
            if(celebration>0)return;
            bool scan=Scanning || mission.Task==TaskId.Core;
            float height=scan?195:mission.Task switch {
                TaskId.Power=>206,TaskId.Signal=>196,TaskId.Repair when !mission.Removed=>162,_=>153};
            cardY=wide?(H-height)*.5f:H-height-14;
            float b=cardW,a=cardX,y=cardY;
            Box(new Rect(a,y,b,height),Panel,18);
            if(!training && mission.Blocked && (!Scanning || lost>7))
            {
                Label(new Rect(a+14,y+10,b-28,62),scanHelp,18,White,true);
                Button(new Rect(a+14,y+80,b-28,54),"Привязать заново",Reposition,true,lost>2);
                return;
            }
            if(training && down && start.y>120 && (wide?start.x<cardX:start.y<cardY-6))
                orbiting=true;
            if(orbiting && held){yaw+=(cursor.x-lastX)*.53f;lastX=cursor.x;}
            string guide=null;
            if(scan)
            {
                guide=training?"В тренировке можно вращать станцию пальцем":scanHelp;
                if(!training)
                {
                    var c=FromScreen(ar.pixelRect.center);
                    DrawRing(c,valid?Mint:White,17); Dot(c,3,Fire);
                    if(up && Clear && valid && Vector2.Distance(start,c)<37 && Vector2.Distance(cursor,c)<37)next=Place;
                    Button(new Rect(a+14,y+67,(b-36)/2,48),"Стол  38 см",()=>{size=.38f;pollAt=0;},size<.5f);
                    Button(new Rect(a+22+(b-36)/2,y+67,(b-36)/2,48),"Стол  62 см",()=>{size=.62f;pollAt=0;},size>.5f);
                }
                else Label(new Rect(a+12,y+65,b-24,48),"Тренажёр   /   Камера отключена",15,Ice,true);
                Button(new Rect(a+14,y+126,b-28,55),reposition?"Закрепить станцию":"Закрепить ядро",Place,true,training || valid);
            }
            else if(mission.CanDrag)guide=DrawDrag();
            else if(mission.Task==TaskId.Power)guide=DrawWires();
            else if(mission.Task==TaskId.Signal)guide=DrawRadio();
            else if(mission.Task==TaskId.Repair)guide=DrawRepair();
            else
            {
                bool solar=mission.Task==TaskId.Solar,dock=mission.Task==TaskId.Dock;
                guide=solar?"Крепление готово. Разверните оба крыла.":dock?"Корабль у шлюза. Подтвердите стыковку.":"Все системы готовы. Откройте шлюз.";
                Button(new Rect(a+14,y+80,b-28,57),solar?"Раскрыть панели":dock?"Стыковать":"Принять экипаж",()=>{
                    if(solar && mission.Deploy())Advance("Панели раскрываются");
                    else if(dock && mission.Dock())Advance("Шлюз герметичен");
                    else if(!solar && !dock && mission.Welcome())Advance("Экипаж принят");
                },true);
            }
            bool notice=infoLeft>0 && !moving && !tuning && cable<0;
            if(idle>5.5f && !scan && !moving && !tuning && !(mission.Task==TaskId.Dock && mission.Aligned) && !(mission.Task==TaskId.Solar && mission.PanelsAttached) && !(mission.Task==TaskId.Repair && mission.Removed))
                guide=Hints[mission.Completed];
            Label(new Rect(a+14,y+6,b-28,55),notice?info:guide,17,notice?(wrong?Rose:Mint):White,true);
        }

        void DrawRing(Vector2 c,Color color,float radius)
        {
            for(int i=0;i<24;i++)
            {
                if(i%6==0)continue;
                float a=i*PI/12,b=a+PI/12;
                Line(c+new Vector2(Cos(a),Sin(a))*radius,c+new Vector2(Cos(b),Sin(b))*radius,3,color);
            }
        }

        Rect PieceCard => new(cardX+13,cardY+73,cardW-123,64);
        string DrawDrag()
        {
            int id=(int)mission.Needed;
            var def=station.Modules[id];
            var port=station.Ports[id];
            var root=station.Root;
            var goal=root.TransformPoint(port.LocalCenter);
            var pixel=View.WorldToScreenPoint(goal);
            target=FromScreen(pixel);
            var r=PieceCard;
            bool inside=pixel.z>0 && new Rect(16,123,wide?cardX-32:W-32,(wide?H:cardY)-140).Contains(target);
            if(inside)
            {
                DrawRing(target,moving?(fits?Mint:Fire):Ice,24+2*Sin(Clock*5));
                Dot(target,5,Navy);Dot(target,3,Mint);
            }
            if(down && r.Contains(start) && inside){moving=true;movingId=id;}
            Box(r,moving?Ice:Fire,14);
            Label(new Rect(r.x+5,r.y+4,r.width-10,32),def.Name,17,Navy,true);
            Label(new Rect(r.x+4,r.y+34,r.width-8,23),moving?"ОТПУСТИТЕ У ЦЕЛИ":"ТЯНИТЕ К КОЛЬЦУ",11,Navy,true);
            Button(new Rect(r.xMax+9,r.y,88,64),turns==0?"Поворот":(turns*90)+"°",()=>turns=(turns+1)%4);
            var hint=inside?"Перетащите деталь на голубое кольцо":"Наведите камеру на станцию или отойдите";
            if(idle>5.5f && inside && !moving)
            {
                float t=Repeat((idle-5.5f)*.55f,1);
                var finger=Vector2.Lerp(r.center,target,SmoothStep(0,1,t));
                Dot(finger,13,Ink(0x66dcff,.42f)); Dot(finger,6,White);
            }
            if(!moving)return turns==0?hint:"Совместите разъём. Верните поворот к 0°.";
            def.Model.gameObject.SetActive(true);
            var world=View.ScreenToWorldPoint(new Vector3(ToScreen(cursor).x,ToScreen(cursor).y,Max(.04f,pixel.z)));
            def.Model.position=world;
            def.Model.localRotation=Quaternion.Euler(0,turns*90,0);
            dist=Vector3.Distance(world,goal);
            angleOff=Quaternion.Angle(def.Model.localRotation*port.Mated,port.Mated);
            fits=inside && port.Fits(def.Plug,dist,angleOff);
            if(fits)def.Model.position=goal;
            else if(inside)Line(cursor,target,2,Ice);
            if(up)
            {
                if(fits && mission.Attach(port,def.Plug,dist,angleOff))
                {
                    if(id==0)Advance("Жилой отсек подключён");
                    else if(id==2)Advance("Блок заменён");
                    else Say(id==1?"Панели на месте":"Корабль у шлюза");
                }
                else Say(angleOff>20?"Поверните деталь обратно к 0°":"Промах. Отпустите на кольце",true);
            }
            return fits?"Отпустите деталь":angleOff>20?"Неверный угол разъёма":"Совместите палец с кольцом";
        }

        Vector2 Jack(int id,bool output)=>new(output?cardX+cardW-51:cardX+51,cardY+93+62*(output?1-id:id));
        string DrawWires()
        {
            for(int i=0;i<2;i++)
            {
                var a=Jack(i,false); var b=Jack(i,true);
                Color color=i==0?Fire:Ice;
                bool done=(mission.Circuits & (1<<i))!=0;
                if(done)Line(a,b,5,color);
                if(cable==i && held)Line(a,cursor,4,color);
                if(!done && down && Vector2.Distance(a,start)<29)cable=i;
                bool hit=up && Vector2.Distance(b,cursor)<29;
                if(hit && (cable>=0 || selected>=0))
                {
                    int from=cable>=0?cable:selected,to=i;
                    next=()=>{
                        if(!mission.Wire(from,to))Say("Разные контакты. Сверьте буквы",true);
                        else if(mission.Completed==4)Advance("Питание включено");
                        else Say("Первая цепь замкнута");
                        selected=-1;
                    };
                }
            }
            if(up && cable>=0 && Vector2.Distance(cursor,Jack(cable,false))<30)
            {selected=cable; Sound(0);}
            for(int i=0;i<2;i++)for(int j=0;j<2;j++)
            {
                var p=Jack(i,j==1); bool done=(mission.Circuits & (1<<i))!=0;
                var c=i==0?Fire:Ice;
                if(j==0 && (cable==i || selected==i))DrawRing(p,White,28);
                Dot(p,24,c); Dot(p,19,done?Mint:Navy);
                Label(new Rect(p.x-20,p.y-17,40,34),i==0?"A":"B",20,done?Navy:c,true);
            }
            return "Соедините A с A и B с B";
        }

        Rect Dial=>new(cardX+29,cardY+66,cardW-58,48);
        string DrawRadio()
        {
            var r=Dial;
            if(down && r.Contains(start))tuning=true;
            if(tuning && (held || up))
            {
                mission.Tune((cursor.x-lastX)/r.width*180);
                lastX=cursor.x;
            }
            float X(float value)=>r.x+(value+90)*r.width/180;
            Box(new Rect(r.x,r.center.y-3,r.width,6),Slate,3);
            Box(new Rect(X(27),r.center.y-9,X(43)-X(27),18),Mint,5);
            Dot(new Vector2(X(mission.Bearing),r.center.y),14,White);
            Dot(new Vector2(X(mission.Bearing),r.center.y),9,mission.CanLockSignal?Mint:Fire);
            Button(new Rect(cardX+14,cardY+125,cardW-28,56),"Установить связь",()=>{
                if(mission.Connect())Advance("Связь установлена");},true,mission.CanLockSignal);
            return $"Сигнал {RoundToInt(mission.Signal*100)}%   /   Ведите ползунок в зелёную зону";
        }

        Rect Block(int i)=>new(cardX+12+i*(cardW-16)/3,cardY+75,(cardW-40)/3,67);
        string DrawRepair()
        {
            float pulse=.6f+.35f*Sin(Clock*6);
            var p=station.Fault.position;
            var pixel=View.WorldToScreenPoint(p);
            var mark=FromScreen(pixel);
            if(pixel.z>0 && mark.y>144 && mark.y<cardY-24)
            {
                DrawRing(mark,Rose,21+pulse*5);
                if(up && Vector2.Distance(start,mark)<27 && Vector2.Distance(cursor,mark)<27)
                    next=()=>RemoveBlock(1);
            }
            for(int i=0;i<3;i++)
            {
                int id=i;var r=Block(i);
                Button(r,"Блок "+(i+1),()=>RemoveBlock(id));
                Box(new Rect(r.center.x-17,r.yMax-13,34,4),i==1?Color.Lerp(Slate,Rose,pulse):Mint,2);
            }
            return "Найдите и снимите мигающий блок";
        }
        void RemoveBlock(int id)
        {
            if(mission.Remove(id))Say("Неисправный блок снят");
            else Say("Этот блок работает",true);
        }
    }
}
