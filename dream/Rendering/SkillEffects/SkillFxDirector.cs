using Dream.Rendering.Core;
using Dream.Rendering.Effects;
using Dream.Rendering.SkillContracts;
using Dream.Rendering.SkillEffects.Looks;
using Dream.Simulation.Content;
using Dream.Simulation.SkillContracts;
using Vector3 = OpenTK.Mathematics.Vector3;

namespace Dream.Rendering.SkillEffects;

public readonly record struct SkillFxFrame(
    float DeltaSeconds, Vector3 ViewCentre, FxViewBasis Basis, float Night, float Flashes, bool Still, double ClockSeconds);

// Turns the running casts into particles, light, push, sound and held pictures. Each cast it follows has a slot
// of its own, in fixed arrays: nothing is allocated from frame to frame.
public sealed class SkillFxDirector
{
    public const int MaxCasts = 64;
    public const int HeldBudget = 512;

    private const string FaultSource = "cast-effects";
    private const float LateSeconds = 0.15f;
    private const float FadeSeconds = 0.2f;
    private const float SeenWithin = 30f;
    private const float EyeHeight = 0.35f;           // above the body's centre
    private const float EyeAboveFeet = 0.85f;
    private const float FeetBelowBody = EyeAboveFeet - EyeHeight;
    private const int MaxCues = 64;
    private const int MaxLights = 4;
    private const int FullOthers = 8;
    private const int HalfOthers = 8;
    private const int MaxStruck = 6;
    private const int MaxAuras = 25;
    private const float AuraFadeSeconds = 0.2f;
    private const float Nonsense = 1e6f;             // no place, age or mark of the game is this large

    // What has to stay free beyond the reserve before a cast gets a better form than in the frame before. It is more
    // than the extras of the own cast come and go by, so that no form changes back and forth with them.
    private const int SpareQuads = 24;
    private const float SpareArea = HeldQuads.MaxArea / 10f;

    // The groups of WriteHeld, after the aiming mark, in the order in which they are written.
    private const int OwnCast = 0;
    private const int FallingMark = 1;
    private const int CanStrike = 2;
    private const int Struck = 3;

    private sealed class Slot(ISkillFxWorld world, ProbeBudget budget)
    {
        public readonly CastMemory Memory = new(world, budget);
        public bool Used;
        public bool Silent;                          // faded or failed: kept until its cast has left the list
        public bool Listed;
        public CastView View;                        // the last one, checked
        public SkillDefinition Skill = null!;
        public SkillLook Look;
        public bool Cues;                            // the look is known and the marks can be followed
        public bool Draws;
        public float LastStrike;
        public float ArriveSeconds;                  // +infinity without an Arrive mark
        public LookDetail Detail;
        public LookRoom Room;                        // of its core in the last frame that wrote it
        public ulong Fired;
        public float Running;                        // the age, also when the cast has ended
        public float EndedAt;
        public float BodyStopsAt;
        public float Fade;
        public float BodyFade;
        public Vector3 Body;
        public bool HasBody;
        public bool HoldsBow;
        public Vector3? ReleaseEye;
        public Vector3? LandingEye;
        public bool Far;
        public float Distance;
        public int StruckTargets;

        public float Age => MathF.Min(Running, EndedAt);

        public bool PastStrikes => Age >= LastStrike || Running >= EndedAt;
    }

    // Passes on only the sounds: for a cast too far away to be seen.
    private sealed class HeardOnly(ISkillFxStage stage) : ISkillFxStage
    {
        public bool Emit(in FxParticle particle) => false;

        public void HoldLight(Vector3 position, float radius, Vector3 color)
        {
        }

        public void Kick(Vector3 direction, float strength, float seconds)
        {
        }

        public void Sound(SkillSound sound, Vector3 position, float volume, float pitch) =>
            stage.Sound(sound, position, volume, pitch);
    }

    private readonly ISkillFxStage _stage;
    private readonly ISkillFxStage _heard;
    private readonly ISkillFxWorld _world;
    private readonly ILooks _looks;
    private readonly ContentCatalog _content;
    private readonly IRenderFaultSink _faults;
    private readonly SkillHitSounds _hits;
    private readonly ProbeBudget _probes = new();
    private readonly HeldQuads _held = new();
    private readonly Slot[] _slots = new Slot[MaxCasts];
    private readonly HashSet<string> _reported = new(StringComparer.Ordinal);

    // Casts whose look failed, so that none is taken up again should it lose its slot.
    private readonly int[] _failed = new int[16];
    private int _failures;

    // Scratch of one frame.
    private readonly bool[] _taken = new bool[RunningCast.MaxCasts];
    private readonly (int Index, int Class, float Distance)[] _new = new (int, int, float)[RunningCast.MaxCasts];
    private readonly (bool Own, float Strength, LookLight Light)[] _lights = new (bool, float, LookLight)[MaxLights];
    private int _lightCount;
    private readonly (int Slot, int Group, float Distance)[] _order = new (int, int, float)[MaxCasts];
    private readonly (int Quads, float Area)[] _least = new (int, float)[MaxCasts];
    private readonly CastView[] _views = new CastView[MaxCasts];
    private readonly Slot[] _viewSlots = new Slot[MaxCasts];
    private readonly (Strengthening Held, Vector3 Feet, float Strength, float Distance)[] _auras =
        new (Strengthening, Vector3, float, float)[MaxAuras];
    private int _auraCount;

    // How much of each listed actor's aura is shown, kept from frame to frame: this frame's and the last one's.
    private (int Actor, float Shown)[] _shown = new (int, float)[RunningCast.MaxCasts];
    private (int Actor, float Shown)[] _shownBefore = new (int, float)[RunningCast.MaxCasts];
    private int _shownCount;
    private SkillFxFrame _frame;

    public SkillFxDirector(ISkillFxStage stage, ISkillFxWorld world)
        : this(stage, world, new LookTable(), ContentCatalog.Shipped, RenderFaultLog.Shared)
    {
    }

    internal SkillFxDirector(
        ISkillFxStage stage, ISkillFxWorld world, ILooks looks, ContentCatalog content, IRenderFaultSink faults)
    {
        ArgumentNullException.ThrowIfNull(stage);
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(looks);
        ArgumentNullException.ThrowIfNull(content);
        ArgumentNullException.ThrowIfNull(faults);
        _stage = stage;
        _heard = new HeardOnly(stage);
        _world = world;
        _looks = looks;
        _content = content;
        _faults = faults;
        _hits = new SkillHitSounds(stage, world, content);
        for (int i = 0; i < _slots.Length; i++)
        {
            _slots[i] = new Slot(world, _probes);
        }
    }

    // Once per frame: cues, lights, kick, sound.
    public void Advance(IRunningCasts casts, in SkillFxFrame frame)
    {
        ArgumentNullException.ThrowIfNull(casts);
        _frame = Checked(in frame);
        _probes.Left = ProbeBudget.PerFrame;
        _lightCount = 0;

        Follow(casts);
        OpenNew(casts);
        foreach (Slot slot in _slots)
        {
            if (slot.Used && !slot.Silent)
            {
                Play(slot);
            }
        }

        HoldAuras(casts);
        for (int i = 0; i < _lightCount; i++)
        {
            LookLight light = _lights[i].Light;
            _stage.HoldLight(light.Place, light.Radius, light.Colour);
        }
    }

    // After Advance. Returns the end index of what was written.
    public int WriteHeld(FxInstance[] destination, int start, in AimPreview aim)
    {
        ArgumentNullException.ThrowIfNull(destination);
        _held.Begin(destination, start);
        if (aim.Visible)
        {
            AimMarkLook.Write(in aim, _world, _frame.Night, _held);
        }

        int count = Order();
        int next = 0;

        // The own casts whole, core and extras.
        for (; next < count && _order[next].Group == OwnCast; next++)
        {
            Slot own = _slots[_order[next].Slot];
            Write(own, extras: false, LookRoom.Enough);
            Write(own, extras: true, LookRoom.Enough);
        }

        int others = next;
        (int Quads, float Area) after = Reserve(others, count);
        for (; next < count; next++)
        {
            after = (after.Quads - _least[next].Quads, after.Area - _least[next].Area);
            WriteCore(_slots[_order[next].Slot], after);
        }

        WriteAuras();
        for (int i = others; i < count; i++)
        {
            Slot slot = _slots[_order[i].Slot];
            Write(slot, extras: true, slot.Room);
        }

        _held.Strength = 1f;
        return _held.End;
    }

    // For the sounds of hits.
    public void OnDamage(int targetActorId, Vector3 place)
    {
        if (!IsSane(place))
        {
            return;
        }

        int count = 0;
        foreach (Slot slot in _slots)
        {
            if (slot.Used && !slot.Silent && slot.Cues)
            {
                // At the age the slot has reached; the fan of Multishot opens where it was released.
                CastView view = slot.View with { AgeSeconds = slot.Running, EndedAtSeconds = slot.EndedAt };
                if (slot.Look == SkillLook.Multishot && slot.ReleaseEye is { } released)
                {
                    view = view with { Feet = released - new Vector3(0f, EyeAboveFeet, 0f) };
                }

                _views[count] = view;
                _viewSlots[count] = slot;
                count++;
            }
        }

        int index = _hits.OnDamage(_views.AsSpan(0, count), targetActorId, place);
        if ((uint)index >= (uint)count)
        {
            return;
        }

        Slot struck = _viewSlots[index];
        if (struck.Look == SkillLook.Multishot && struck.StruckTargets < MaxStruck)
        {
            LookFrame look = FrameOf(struck, struck.Room);
            try
            {
                MultishotLook.Struck(in look, place, struck.StruckTargets++, struck.Far ? _heard : _stage);
            }
            catch (Exception exception)
            {
                Drop(struck, exception);
            }
        }
    }

    // On a join.
    public void Clear()
    {
        foreach (Slot slot in _slots)
        {
            slot.Used = false;
        }

        Array.Clear(_failed);
        _auraCount = 0;
        _shownCount = 0;
        _hits.Clear();
    }

    // Brings each slot up to date with its cast, or runs it on its own clock once the list has dropped that.
    private void Follow(IRunningCasts casts)
    {
        Array.Clear(_taken);
        int count = Math.Min(casts.Count, RunningCast.MaxCasts);
        foreach (Slot slot in _slots)
        {
            if (!slot.Used)
            {
                continue;
            }

            int index = 0;
            while (index < count && casts[index].Serial != slot.View.Serial)
            {
                index++;
            }

            if (index < count)
            {
                _taken[index] = true;
                Update(slot, CastView.From(in casts[index]));
            }
            else
            {
                RunOn(slot);
            }
        }
    }

    private void RunOn(Slot slot)
    {
        if (slot.Listed)
        {
            slot.Listed = false;
            bool ended = slot.Running >= slot.EndedAt;
            ReadOnlySpan<float> marks = slot.View.Marks.Span;

            // A cast that ran to its last mark leaves at once, as does one of which nothing is left to show.
            if (slot.Silent || !slot.Cues || (!ended && (marks.Length == 0 || slot.Running >= marks[^1])))
            {
                slot.Used = false;
                return;
            }

            // One that vanishes without an end stands still where it was last seen, and fires nothing more.
            if (!ended)
            {
                slot.EndedAt = slot.Running;
                slot.BodyStopsAt = slot.Running;
                slot.Cues = false;
            }
        }

        slot.Running += _frame.DeltaSeconds;
        Measure(slot);
        Fade(slot);
    }

    private void Update(Slot slot, in CastView cast)
    {
        slot.Listed = true;
        CastView view = Checked(in cast);
        slot.View = view;
        slot.Running = view.AgeSeconds;
        slot.EndedAt = float.IsNaN(view.EndedAtSeconds) ? float.PositiveInfinity : view.EndedAtSeconds;
        slot.BodyStopsAt = float.IsNaN(view.BodyStopsAtSeconds) ? slot.EndedAt : view.BodyStopsAtSeconds;
        if (!(MathF.Abs(view.AgeSeconds) <= Nonsense) || !IsSane(view.Feet))
        {
            slot.Cues = false;
            slot.Draws = false;
        }

        if (slot.Silent)
        {
            return;
        }

        // The body as it is drawn now, until it stops.
        if (!(slot.Running > MathF.Max(slot.EndedAt, slot.BodyStopsAt)) &&
            _world.TryBody(view.CasterActorId, out Vector3 body) && IsSane(body))
        {
            slot.Body = body;
            slot.HasBody = true;
        }

        if (slot.HasBody && slot.Running >= 0f && !(slot.Running > slot.BodyStopsAt))
        {
            slot.Memory.Record(slot.Body, slot.Running);
        }

        ReadOnlySpan<float> marks = view.Marks.Span;
        if (slot.ReleaseEye is null && marks.Length > 0 && slot.Age >= marks[0])
        {
            slot.ReleaseEye = EyeNow(slot);
        }

        if (slot.LandingEye is null && slot.Age >= slot.ArriveSeconds)
        {
            slot.LandingEye = slot.HasBody ? EyeNow(slot) : LandingWithoutBody(in view);
        }

        Measure(slot);
        Fade(slot);
    }

    private void Fade(Slot slot)
    {
        slot.Fade = Share(slot.Running - slot.EndedAt);
        slot.BodyFade = Share(slot.Running - slot.BodyStopsAt);
        if (slot.Fade <= 0f && slot.BodyFade <= 0f)
        {
            if (slot.Listed)
            {
                slot.Silent = true;
                slot.Fade = 0f;
            }
            else
            {
                slot.Used = false;
            }
        }

        static float Share(float since) => since > 0f ? Math.Clamp(1f - (since / FadeSeconds), 0f, 1f) : 1f;
    }

    private void Measure(Slot slot)
    {
        slot.Distance = DistanceOf(slot.HasBody ? slot.Body : slot.View.Feet, slot.View.Target);
        slot.Far = slot.Distance > SeenWithin;
    }

    // To the body or the target, whichever is nearer.
    private float DistanceOf(Vector3 body, Vector3? target)
    {
        float distance = (body - _frame.ViewCentre).Length;
        if (target is { } aimed)
        {
            distance = MathF.Min(distance, (aimed - _frame.ViewCentre).Length);
        }

        return float.IsFinite(distance) ? distance : 0f;
    }

    // Gives slots to the casts that have none: the most important first, and among those the nearest.
    private void OpenNew(IRunningCasts casts)
    {
        int count = Math.Min(casts.Count, RunningCast.MaxCasts);
        int waiting = 0;
        for (int i = 0; i < count; i++)
        {
            if (_taken[i])
            {
                continue;
            }

            ref readonly RunningCast cast = ref casts[i];
            if (Array.IndexOf(_failed, cast.Serial) >= 0)
            {
                continue;
            }

            bool past = cast.Ended || cast.AgeSeconds >= StrikeOf(cast.SkillKey, cast.Marks.Span);
            int rank = cast.IsLocal ? 0 : past ? 2 : 1;
            Vector3 body = _world.TryBody(cast.CasterActorId, out Vector3 centre) && IsSane(centre) ? centre : cast.Origin;
            float distance = DistanceOf(body, cast.Target);

            int at = waiting++;
            while (at > 0 && (rank < _new[at - 1].Class || (rank == _new[at - 1].Class && distance < _new[at - 1].Distance)))
            {
                _new[at] = _new[at - 1];
                at--;
            }

            _new[at] = (i, rank, distance);
        }

        for (int n = 0; n < waiting; n++)
        {
            (int index, int rank, float distance) = _new[n];
            Slot? slot = SlotFor(rank, distance);
            if (slot is not null)
            {
                Open(slot, CastView.From(in casts[index]));
            }
        }
    }

    // A free slot, else the one of the least important cast if that matters less than the new one.
    private Slot? SlotFor(int rank, float distance)
    {
        Slot? worst = null;
        int worstRank = 0;
        foreach (Slot slot in _slots)
        {
            if (!slot.Used)
            {
                return slot;
            }

            int other = slot.Silent ? 3 : slot.View.IsLocal ? 0 : slot.PastStrikes ? 2 : 1;
            if (worst is null || other > worstRank || (other == worstRank && slot.Distance > worst.Distance))
            {
                worst = slot;
                worstRank = other;
            }
        }

        // The own one never gives way.
        bool gives = worstRank > 0 && (rank < worstRank || (rank == worstRank && distance < worst!.Distance));
        return gives ? worst : null;
    }

    private void Open(Slot slot, in CastView cast)
    {
        slot.Used = false;
        LookDetail detail = DetailFor(cast.IsLocal);

        slot.Used = true;
        slot.Silent = false;
        slot.Detail = detail;
        slot.Room = LookRoom.Enough;
        slot.Fired = 0;
        slot.Body = default;
        slot.HasBody = false;
        slot.ReleaseEye = null;
        slot.LandingEye = null;
        slot.StruckTargets = 0;
        slot.Memory.Reset();
        slot.HoldsBow = _world.HoldsBow(cast.CasterActorId);
        Learn(slot, in cast);

        // First seen after a mark: its place was not seen.
        ReadOnlySpan<float> marks = cast.Marks.Span;
        if (marks.Length > 0 && cast.AgeSeconds > marks[0])
        {
            slot.ReleaseEye = (IsSane(cast.Feet) ? cast.Feet : default) + new Vector3(0f, EyeAboveFeet, 0f);
        }

        if (cast.AgeSeconds > slot.ArriveSeconds)
        {
            slot.LandingEye = LandingWithoutBody(in cast);
        }

        Update(slot, in cast);
    }

    // What the content says about the skill, and whether its marks can be followed.
    private void Learn(Slot slot, in CastView cast)
    {
        bool known = _content.TryGetSkill(cast.SkillKey, out SkillDefinition skill);
        SkillLook look = known ? SkillLooks.Of(cast.SkillKey) : SkillLook.None;
        ReadOnlySpan<float> marks = cast.Marks.Span;
        slot.Skill = skill;
        slot.Look = look;
        slot.Cues = look != SkillLook.None && Ascending(marks);
        slot.Draws = slot.Cues;
        slot.LastStrike = StrikeOf(cast.SkillKey, marks);
        slot.ArriveSeconds = float.PositiveInfinity;
        if (look == SkillLook.None)
        {
            Report(cast.SkillKey, "has no look");
            return;
        }

        ReadOnlySpan<SkillMark> kinds = skill.Timing.Marks.Span;
        for (int i = 0; i < kinds.Length && i < marks.Length; i++)
        {
            if (kinds[i].Kind == SkillMarkKind.Arrive)
            {
                slot.ArriveSeconds = marks[i];
                break;
            }
        }

        if (slot.Draws && marks.Length < _looks.MarksNeeded(look))
        {
            slot.Draws = false;
            Report(cast.SkillKey, $"has only {marks.Length} marks");
        }
    }

    // The age of the last mark at which the skill strikes. The bolts of a fan fly on to the end.
    private float StrikeOf(string key, ReadOnlySpan<float> marks)
    {
        if (marks.Length == 0 || !_content.TryGetSkill(key, out SkillDefinition skill))
        {
            return float.PositiveInfinity;
        }

        ReadOnlySpan<SkillMark> kinds = skill.Timing.Marks.Span;
        int last = Math.Min(kinds.Length, marks.Length) - 1;
        while (last > 0 && skill.Kind != SkillKind.BoltFan && kinds[last].Kind is SkillMarkKind.End or SkillMarkKind.SpinEnd)
        {
            last--;
        }

        return last >= 0 ? marks[last] : float.PositiveInfinity;
    }

    // Once per key.
    private void Report(string key, string what)
    {
        if (_reported.Add(key))
        {
            _faults.Report(FaultSource, new InvalidOperationException($"The skill '{key}' {what}."));
        }
    }

    // The own casts in full; the others nearest first, as far as the levels have places left.
    private LookDetail DetailFor(bool local)
    {
        if (local)
        {
            return LookDetail.Full;
        }

        int full = 0, half = 0;
        foreach (Slot slot in _slots)
        {
            if (slot.Used && !slot.Silent && !slot.View.IsLocal)
            {
                full += slot.Detail == LookDetail.Full ? 1 : 0;
                half += slot.Detail == LookDetail.Half ? 1 : 0;
            }
        }

        return full < FullOthers ? LookDetail.Full : half < HalfOthers ? LookDetail.Half : LookDetail.Core;
    }

    // The cues that are due, and the light.
    private void Play(Slot slot)
    {
        if (!slot.Cues && !slot.Draws)
        {
            return;
        }

        try
        {
            LookFrame look = FrameOf(slot, LookRoom.Enough);
            if (slot.Cues)
            {
                Fire(slot, in look);
            }

            if (slot.Draws && !slot.Far && slot.Fade > 0f && slot.Age >= 0f && _looks.TryLight(slot.Look, in look, out LookLight light))
            {
                Offer(light with { Colour = light.Colour * slot.Fade }, slot.View.IsLocal);
            }
        }
        catch (Exception exception)
        {
            Drop(slot, exception);
        }
    }

    private void Fire(Slot slot, in LookFrame look)
    {
        float due = MathF.Min(slot.Running, slot.EndedAt);
        int cues = Math.Min(_looks.CueCount(slot.Look), MaxCues);
        for (int cue = 0; cue < cues; cue++)
        {
            ulong bit = 1UL << cue;
            if ((slot.Fired & bit) != 0)
            {
                continue;
            }

            float seconds = _looks.CueSeconds(slot.Look, cue, in look);
            if (!(seconds >= 0f && seconds <= due))
            {
                continue;
            }

            slot.Fired |= bit;
            if (slot.Running - seconds <= LateSeconds)
            {
                _looks.Cue(slot.Look, cue, in look, slot.Far ? _heard : _stage);
            }
        }
    }

    private LookFrame FrameOf(Slot slot, LookRoom room)
    {
        Vector3 eye = EyeNow(slot);
        return new LookFrame
        {
            Cast = slot.View,
            Skill = slot.Skill,
            Detail = slot.Detail,
            Room = room,
            Age = slot.Age,
            BodyAge = MathF.Min(slot.Running, slot.BodyStopsAt),
            Fade = slot.Fade,
            BodyFade = slot.BodyFade,
            Body = slot.HasBody ? slot.Body : slot.View.Feet,
            HasBody = slot.HasBody,
            Eye = eye,
            ReleaseEye = slot.ReleaseEye ?? eye,
            LandingEye = slot.LandingEye ?? eye,
            HoldsBow = slot.HoldsBow,
            Night = _frame.Night,
            Flashes = _frame.Flashes,
            Still = _frame.Still,
            Basis = _frame.Basis,
            Memory = slot.Memory
        };
    }

    private static Vector3 EyeNow(Slot slot) => slot.HasBody
        ? slot.Body + new Vector3(0f, EyeHeight, 0f)
        : slot.View.Feet + new Vector3(0f, EyeAboveFeet, 0f);

    // Where a cast arrives when no body shows it: at its target, and at the feet only without one.
    private static Vector3 LandingWithoutBody(in CastView cast)
    {
        Vector3 place = cast.Target is { } target && IsSane(target) ? target
            : IsSane(cast.Feet) ? cast.Feet
            : default;
        return place + new Vector3(0f, EyeAboveFeet, 0f);
    }

    // Keeps the four lights that matter most: the own cast first, then the strongest at the view centre.
    private void Offer(in LookLight light, bool own)
    {
        float peak = MathF.Max(light.Colour.X, MathF.Max(light.Colour.Y, light.Colour.Z));
        if (!(peak > 0f) || !float.IsFinite(peak) || !IsSane(light.Place) || !(light.Radius > 0f && light.Radius <= Nonsense))
        {
            return;
        }

        float reach = (light.Place - _frame.ViewCentre).LengthSquared / (light.Radius * light.Radius);
        float strength = peak / (1f + reach);
        int at = _lightCount;
        while (at > 0 && (own && !_lights[at - 1].Own || own == _lights[at - 1].Own && strength > _lights[at - 1].Strength))
        {
            if (at < MaxLights)
            {
                _lights[at] = _lights[at - 1];
            }

            at--;
        }

        if (at < MaxLights)
        {
            _lights[at] = (own, strength, light);
            _lightCount = Math.Min(_lightCount + 1, MaxLights);
        }
    }

    // The auras of the listed strengthenings, which belong to no slot: how much of each is shown, and which of
    // them are drawn, the own one first and then the nearest.
    private void HoldAuras(IRunningCasts casts)
    {
        (_shown, _shownBefore) = (_shownBefore, _shown);
        int before = _shownCount;
        _shownCount = 0;
        _auraCount = 0;
        int count = Math.Min(casts.StrengtheningCount, _shown.Length);
        for (int i = 0; i < count; i++)
        {
            ref readonly Strengthening held = ref casts.StrengtheningAt(i);
            if (!(MathF.Abs(held.AgeSeconds) <= Nonsense) || !float.IsFinite(held.RemainingSeconds) ||
                !float.IsFinite(held.EndedForSeconds))
            {
                continue;
            }

            float shown = ShownStrength(in held, before);
            _shown[_shownCount++] = (held.ActorId, shown);
            if (!(shown > 0f) || !_world.TryBody(held.ActorId, out Vector3 body) || !IsSane(body))
            {
                continue;
            }

            float distance = (body - _frame.ViewCentre).Length;
            if (distance <= SeenWithin)
            {
                Keep(in held, body - new Vector3(0f, FeetBelowBody, 0f), shown, held.IsLocal ? -1f : distance);
            }
        }

        for (int i = 0; i < _auraCount; i++)
        {
            ref readonly var aura = ref _auras[i];
            if (AuraLook.TryLight(in aura.Held, aura.Strength, aura.Feet, in _frame, out LookLight light))
            {
                Offer(in light, aura.Held.IsLocal);
            }
        }
    }

    // It moves towards what the strengthening asks for, in 0.2 s from nothing to all. TotalSeconds says nothing
    // here: a death shortens it to the age, and a renewal lets the age run past it.
    private float ShownStrength(in Strengthening held, int before)
    {
        float aim = held.EndedForSeconds > 0f ? 0f : Math.Clamp(held.RemainingSeconds, 0f, 1f);
        for (int i = 0; i < before; i++)
        {
            if (_shownBefore[i].Actor == held.ActorId)
            {
                float step = _frame.DeltaSeconds / AuraFadeSeconds;
                float last = _shownBefore[i].Shown;
                return last + Math.Clamp(aim - last, -step, step);
            }
        }

        // First seen: in the middle of its time it is there at once.
        return Math.Clamp(held.AgeSeconds / AuraFadeSeconds, 0f, aim);
    }

    private void Keep(in Strengthening held, Vector3 feet, float strength, float distance)
    {
        int at = _auraCount;
        while (at > 0 && distance < _auras[at - 1].Distance)
        {
            if (at < MaxAuras)
            {
                _auras[at] = _auras[at - 1];
            }

            at--;
        }

        if (at < MaxAuras)
        {
            _auras[at] = (held, feet, strength, distance);
            _auraCount = Math.Min(_auraCount + 1, MaxAuras);
        }
    }

    // The slots that have something held to show, in the order in which they are written.
    private int Order()
    {
        int count = 0;
        for (int i = 0; i < _slots.Length; i++)
        {
            Slot slot = _slots[i];
            if (!slot.Used || slot.Silent || !slot.Draws || slot.Far || !(slot.Age >= 0f))
            {
                continue;
            }

            int group = slot.View.IsLocal ? OwnCast
                : slot.PastStrikes ? Struck
                : slot.Look == SkillLook.FallingStar ? FallingMark
                : CanStrike;

            int at = count++;
            while (at > 0 && (group < _order[at - 1].Group ||
                (group == _order[at - 1].Group && (slot.Distance < _order[at - 1].Distance ||
                    (slot.Distance == _order[at - 1].Distance && slot.View.Serial < _slots[_order[at - 1].Slot].View.Serial)))))
            {
                _order[at] = _order[at - 1];
                at--;
            }

            _order[at] = (i, group, slot.Distance);
        }

        return count;
    }

    // What the others need at the least: each of their cores, and the auras. It is measured by writing each and
    // taking it back.
    private (int Quads, float Area) Reserve(int from, int count)
    {
        (int Count, float Area) start = _held.Save();
        (int Quads, float Area) all = default;
        for (int i = from; i < count; i++)
        {
            Write(_slots[_order[i].Slot], extras: false, LookRoom.Least);
            _least[i] = (_held.Count - start.Count, _held.Area - start.Area);
            all = (all.Quads + _least[i].Quads, all.Area + _least[i].Area);
            _held.Restore(start);
        }

        WriteAuras();
        all = (all.Quads + _held.Count - start.Count, all.Area + _held.Area - start.Area);
        _held.Restore(start);
        return all;
    }

    // The best form that leaves room for what comes after it; where none does, the least, as far as it fits. Only
    // the mark of a Falling Star has a form of its own for little room.
    private void WriteCore(Slot slot, (int Quads, float Area) after)
    {
        if (TryWriteCore(slot, LookRoom.Enough, after) ||
            (slot.Look == SkillLook.FallingStar && TryWriteCore(slot, LookRoom.Little, after)))
        {
            return;
        }

        slot.Room = LookRoom.Least;
        Write(slot, extras: false, LookRoom.Least);
    }

    private bool TryWriteCore(Slot slot, LookRoom room, (int Quads, float Area) after)
    {
        bool better = room < slot.Room;
        int quads = after.Quads + (better ? SpareQuads : 0);
        float area = after.Area + (better ? SpareArea : 0f);
        (int Count, float Area) before = _held.Save();
        int refused = _held.Refused;
        Write(slot, extras: false, room);
        if (_held.Refused == refused && _held.Count + quads <= _held.Room && _held.Area + area <= HeldQuads.MaxArea)
        {
            slot.Room = room;
            return true;
        }

        _held.Restore(before);
        return false;
    }

    private void WriteAuras()
    {
        _held.Strength = 1f;
        for (int i = 0; i < _auraCount; i++)
        {
            AuraLook.Write(in _auras[i].Held, _auras[i].Strength, _auras[i].Feet, in _frame, _held);
        }
    }

    private void Write(Slot slot, bool extras, LookRoom room)
    {
        if (slot.Silent)
        {
            return;
        }

        (int Count, float Area) before = _held.Save();
        _held.Strength = slot.Fade;
        try
        {
            LookFrame look = FrameOf(slot, room);
            if (extras)
            {
                _looks.WriteExtras(slot.Look, in look, _held);
            }
            else
            {
                _looks.WriteCore(slot.Look, in look, _held);
            }
        }
        catch (Exception exception)
        {
            _held.Restore(before);
            Drop(slot, exception);
        }
    }

    // A look that fails takes only its own cast away.
    private void Drop(Slot slot, Exception exception)
    {
        slot.Silent = true;
        _failed[_failures++ % _failed.Length] = slot.View.Serial;
        _faults.Report(FaultSource, exception);
    }

    private static SkillFxFrame Checked(in SkillFxFrame frame)
    {
        FxViewBasis basis = IsSane(frame.Basis.Right) && IsSane(frame.Basis.Up) && IsSane(frame.Basis.Back)
            ? frame.Basis
            : new FxViewBasis(Vector3.UnitX, Vector3.UnitY, Vector3.UnitZ);
        return new SkillFxFrame(
            frame.DeltaSeconds > 0f && frame.DeltaSeconds <= Nonsense ? frame.DeltaSeconds : 0f,
            IsSane(frame.ViewCentre) ? frame.ViewCentre : Vector3.Zero,
            basis,
            Unit(frame.Night),
            Unit(frame.Flashes),
            frame.Still,
            double.IsFinite(frame.ClockSeconds) ? frame.ClockSeconds : 0d);

        static float Unit(float value) => value > 0f ? MathF.Min(value, 1f) : 0f;
    }

    // Each vector of a cast is checked here once, so that a look may trust it. The feet and the age are left as
    // they are: a cast whose own are nonsense is not drawn at all.
    private static CastView Checked(in CastView cast)
    {
        Vector3 direction = IsSane(cast.Direction) ? cast.Direction : Vector3.Zero;
        Vector3? target = cast.Target is { } aimed && IsSane(aimed) ? aimed : null;
        return cast with { Direction = direction, Target = target };
    }

    private static bool Ascending(ReadOnlySpan<float> marks)
    {
        float last = -1f;
        foreach (float mark in marks)
        {
            if (!(mark > last && mark <= Nonsense))
            {
                return false;
            }

            last = mark;
        }

        return marks.Length > 0;
    }

    private static bool IsSane(Vector3 value) =>
        MathF.Abs(value.X) <= Nonsense && MathF.Abs(value.Y) <= Nonsense && MathF.Abs(value.Z) <= Nonsense;
}
