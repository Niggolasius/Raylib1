namespace Slices.Core;

public sealed class ActionButton
{
    public required string Id, Label;
    public string Key = "", Cost = "";
    public required Func<bool> On;
    public Func<bool>? Active;
}

public struct Chip
{
    public string Label, Value;
    public uint Color; // 0 = default ink
    public Chip(string label, string value, uint color = 0) { Label = label; Value = value; Color = color; }
}

/// <summary>One playable direction. Pure rules, no rendering.</summary>
public abstract class Slice
{
    public Sim Sim = null!;
    public abstract string Id { get; }
    public abstract string Name { get; }
    public abstract string Ref { get; }
    public abstract string Pitch { get; }
    public abstract string Judge { get; }
    public abstract string Help { get; }
    public virtual uint Ground => 0x3a3427ff;
    public virtual bool NoWasdPan => false;

    public readonly List<ActionButton> Buttons = new();
    public float CamX, CamY, CamZ = 1;
    public string ToastText = "", ToastSub = "";
    public int ToastSeq;
    public bool Ended, Won;
    public string EndText = "";
    public float T;

    public virtual void Init() { }
    public virtual void Goal(int i) => Sim.DefaultGoal(i);
    public virtual bool Leash(int i, int j) => true;
    public virtual void Flee(int i)
    {
        var s = Sim; s.Gdx = s.Team[i] == 1 ? 1 : -1; s.Gdy = 0;
        if (s.X[i] < 8 || s.X[i] > s.WW - 8) s.Despawn(i);
    }
    public virtual bool Control(int i) => false;
    public virtual void Collide(int i) { }
    public virtual void PreStep() { }
    public virtual void PostStep() { }
    public virtual void OnHit(int a, int v, float dmg) { }
    public virtual void OnDeath(int v, int a) { }
    public virtual void OnBldDead(int b) { }
    public virtual float DmgMul(int a, int v) => 1;
    public virtual void PointerDown(int button, float wx, float wy, bool shift) { }
    public virtual void PointerUp(int button, float wx, float wy) { }
    public virtual void PointerMove(float wx, float wy) { }
    public virtual void Key(string k, bool ctrl) { }
    public virtual bool CamFollow(out float x, out float y) { x = y = 0; return false; }
    public abstract void Hud(List<Chip> chips);

    protected void Toast(string text, string sub = "") { ToastText = text; ToastSub = sub; ToastSeq++; }
    protected void End(bool win, string text) { if (Ended) return; Ended = true; Won = win; EndText = text; }
    protected float Rnd(float a, float b) => Sim.Rnd(a, b);

    public static Slice[] All() => new Slice[] { new Raid(), new Colony(), new Command(), new Front(), new WarlordSlice() };
}
