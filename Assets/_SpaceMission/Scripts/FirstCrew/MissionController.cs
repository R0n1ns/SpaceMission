using UnityEngine;

namespace FirstCrew
{
    public enum TaskId { Core, Habitat, Solar, Power, Signal, Repair, Dock, Crew, Complete }
    public enum Connector { Cabin, Mast, Fuse, Airlock }

    public readonly struct ModuleDefinition
    {
        public readonly Connector Plug;
        public readonly string Name;
        public readonly Transform Model;
        public ModuleDefinition(Connector plug, string name, Transform model)
        { Plug = plug; Name = name; Model = model; }
    }

    // The local +Z axis of the moving piece faces into the socket.
    public sealed class SnapPoint
    {
        public readonly Connector Type;
        public readonly Vector3 LocalCenter;
        public readonly Quaternion Facing;
        public bool Occupied { get; private set; }

        public SnapPoint(Connector type, Vector3 center, Vector3 outward)
        {
            Type = type;
            LocalCenter = center;
            Facing = Quaternion.LookRotation(outward, Mathf.Abs(outward.y) > .9f ? Vector3.forward : Vector3.up);
        }
        public Quaternion Mated => Facing * Quaternion.Euler(0,180,0);
        internal void Reset() => Occupied=false;
        public bool Fits(Connector plug, float metres, float angle) =>
            !Occupied && plug == Type && metres >= 0 && metres <= .04f && Mathf.Abs(angle) <= 20;
        public bool TryLock(Connector plug, float metres, float angle)
        {
            if (!Fits(plug,metres,angle)) return false;
            Occupied = true;
            return true;
        }
    }

    // All transitions are guarded. Losing tracking or pausing never advances the mission.
    public sealed class MissionController
    {
        public TaskId Task { get; private set; }
        public int Completed => (int)Task;
        public int Circuits { get; private set; }
        public bool PanelsAttached { get; private set; }
        public bool Removed { get; private set; }
        public bool Aligned { get; private set; }
        public float Bearing { get; private set; } = -60f;
        public const float Target = 35f;
        public float Signal => Mathf.Clamp01(1 - Mathf.Abs(Bearing - Target) / 110f);
        public bool CanLockSignal => Mathf.Abs(Bearing - Target) <= 8;
        public bool Blocked { get; set; }
        public bool CanDrag => !Blocked && (Task == TaskId.Habitat ||
            Task == TaskId.Solar && !PanelsAttached || Task == TaskId.Repair && Removed ||
            Task == TaskId.Dock && !Aligned);
        public Connector Needed => Task switch
        {
            TaskId.Habitat => Connector.Cabin, TaskId.Solar => Connector.Mast,
            TaskId.Repair => Connector.Fuse, _ => Connector.Airlock
        };

        bool Finish(TaskId expected)
        {
            if (Blocked || Task != expected || Task == TaskId.Complete) return false;
            Task++;
            return true;
        }

        public bool PlaceCore() => Finish(TaskId.Core);
        public bool Attach(SnapPoint socket, Connector plug, float metres, float angle)
        {
            if (!CanDrag || plug != Needed || !socket.TryLock(plug,metres,angle)) return false;
            if (Task == TaskId.Solar) PanelsAttached = true;
            else if (Task == TaskId.Dock) Aligned = true;
            else Finish(Task);
            return true;
        }
        public bool Deploy() => PanelsAttached && Finish(TaskId.Solar);
        public bool Wire(int left, int right)
        {
            if (Blocked || Task != TaskId.Power || left < 0 || left > 1 || left != right ||
                (Circuits & (1 << left)) != 0) return false;
            Circuits |= 1 << left;
            if (Circuits == 3) Finish(TaskId.Power);
            return true;
        }
        public void Tune(float change)
        {
            if (!Blocked && Task == TaskId.Signal)
                Bearing = Mathf.Clamp(Bearing + change,-90,90);
        }
        public bool Connect() => CanLockSignal && Finish(TaskId.Signal);
        public bool Remove(int index)
        {
            if (Blocked || Task != TaskId.Repair || Removed || index != 1) return false;
            Removed = true;
            return true;
        }
        public bool Dock() => Aligned && Finish(TaskId.Dock);
        public bool Welcome() => Finish(TaskId.Crew);
    }
}
