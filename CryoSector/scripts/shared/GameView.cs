using Godot;
using CryoSector.Data;
using CryoSector.Logic;
using V = System.Numerics.Vector2;

// All views share the same 1920 × 1080 canvas. Godot converts the input through
// the viewport stretch transform, including the black bars on a wider screen.
public abstract partial class GameView : Control
{
    protected static readonly Color Panel = Rgb(10, 25, 41, 242), Muted = Rgb(164, 194, 205),
        Amber = Rgb(255, 195, 92), Danger = Rgb(255, 105, 94), Teal = Rgb(0, 220, 200),
        White = Colors.White, Gray = Rgb(200, 200, 200);
    protected static Color Rgb(int r, int g, int b, int a = 255) => new(r / 255f, g / 255f, b / 255f, a / 255f);
    protected static Color WithAlpha(Color c, float a) => new(c, c.A * Math.Clamp(a, 0, 1));
    protected static Vector2 G(V p) => new(p.X, p.Y);
    protected static V N(Vector2 p) => new(p.X, p.Y);

    static readonly Dictionary<string, Texture2D> sprites = [];
    static readonly Dictionary<string, AudioStreamWav> sounds = [];
    static bool initialized;
    Font font = null!;
    readonly Dictionary<string, AudioStreamPlayer> players = [];
    readonly HashSet<Key> pressed = [];
    readonly HashSet<MouseButton> down = [], up = [];
    protected V mouse;
    Vector2 origin, pointer;
    Vector2? pressPosition, releasePosition;
    protected bool ReleaseOver(Rect2 r) => Released && r.HasPoint((releasePosition ?? pointer) - origin);
    protected virtual void UpdateGame(float dt) { }

    // Shift rendering and hit testing together when a panel moves in the scene.
    protected void Origin(Vector2 position)
    {
        origin = position;
        mouse = N(pointer - origin);
        DrawSetTransform(origin);
    }
    protected float wheel;
    protected bool Busy => leaving || fade > 0;
    protected bool Click => !Busy && down.Contains(MouseButton.Left);
    protected bool Released => !Busy && up.Contains(MouseButton.Left);
    protected bool Hold => !Busy && (Click || Input.IsMouseButtonPressed(MouseButton.Left));
    protected bool Hit(Key key) => !Busy && pressed.Contains(key);
    protected bool Held(Key key) => !Busy && Input.IsPhysicalKeyPressed(key);
    protected Vector2? RightPress, RightRelease;
    protected bool Over(float x, float y, float w, float h) => mouse.X >= x && mouse.Y >= y && mouse.X < x + w && mouse.Y < y + h;
    protected bool Over(Rect2 r) => r.HasPoint(G(mouse));

    float fade, elapsed;
    bool leaving;
    static bool reveal;
    protected static int Selection = -1;
    ColorRect curtain = null!;

    public override void _Ready()
    {
        if (!initialized)
        {
            initialized = true;
            Settings.Load();
            GetWindow().MinSize = new(960, 540);
            if (DisplayServer.GetName() != "headless" && !Settings.Current.Fullscreen &&
               DisplayServer.ScreenGetSize().Y < 1080 && GetWindow().Size.Y >= 1080)
            {
                GetWindow().Size = DisplayServer.ScreenGetSize() * 9 / 10;
                GetWindow().MoveToCenter();
            }
            ApplyMode();
        }
        font = GD.Load<Font>("res://assets/fonts/JetBrainsMonoNL-Bold.ttf");
        fade = reveal ? 1 : 0;
        reveal = false;
        curtain = new ColorRect { Color = new Color(0, 0, 0, fade), Size = new(1920, 1080), MouseFilter = MouseFilterEnum.Ignore, ZIndex = 100 };
        AddChild(curtain);
    }

    protected void ApplyMode()
    {
        if (DisplayServer.GetName() != "headless")
            GetWindow().Mode = Settings.Current.Fullscreen ? Window.ModeEnum.Fullscreen : Window.ModeEnum.Windowed;
    }

    protected void Go(string name, int level = -1)
    {
        if (Busy) return;
        Selection = level; leaving = true;
        var tween = CreateTween();
        tween.TweenProperty(curtain, "color:a", 1f, .2);
        tween.TweenCallback(Callable.From(() =>
        {
            reveal = true;
            GetTree().ChangeSceneToFile($"res://scenes/{name}.tscn");
        }));
    }

    public override void _Input(InputEvent e)
    {
        if (Busy) return;
        if (e is InputEventKey { Pressed: true, Echo: false } k)
        {
            pressed.Add(k.PhysicalKeycode);
            pressed.Add(k.Keycode);
        }
        if (e is InputEventMouseButton b)
        {
            if (b.ButtonIndex == MouseButton.Left)
            {
                if (b.Pressed) pressPosition = b.Position;
                else releasePosition = b.Position;
            }
            if (b.ButtonIndex == MouseButton.Right)
            {
                if (b.Pressed) RightPress = b.Position;
                else RightRelease = b.Position;
            }
            (b.Pressed ? down : up).Add(b.ButtonIndex);
            if (b.Pressed) wheel += b.ButtonIndex switch { MouseButton.WheelUp => 1, MouseButton.WheelDown => -1, _ => 0 };
        }
    }

    public override void _Process(double delta)
    {
        elapsed += (float)delta;
        if (!leaving && fade > 0)
        {
            fade = Math.Max(0, fade - (float)delta / .2f);
            curtain.Color = new Color(0, 0, 0, fade);
        }
        pointer = pressPosition ?? releasePosition ?? GetLocalMousePosition();
        mouse = N(pointer);
        UpdateGame((float)delta);
        QueueRedraw();
    }

    public override void _Draw()
    {
        if (!IsNodeReady()) return;
        Origin(Vector2.Zero);
        Frame(Math.Min(.2f, elapsed));
        elapsed = 0;
        pressPosition = releasePosition = RightPress = RightRelease = null;
        pressed.Clear(); down.Clear(); up.Clear(); wheel = 0;
    }
    protected abstract void Frame(float dt);

    protected void Play(string id)
    {
        if (DisplayServer.GetName() == "headless") return;
        if (!players.TryGetValue(id, out var player))
        {
            if (!sounds.TryGetValue(id, out var stream))
                sounds[id] = stream = GD.Load<AudioStreamWav>($"res://assets/sector/sounds/{id}.wav");
            players[id] = player = new AudioStreamPlayer { Stream = stream };
            AddChild(player);
        }
        player.VolumeDb = Mathf.LinearToDb(Math.Max(.00001f, Settings.Current.SfxVolume));
        player.Play();
    }

    protected static Texture2D Texture(string id)
    {
        if (!sprites.TryGetValue(id, out var texture))
        {
            sprites[id] = texture = GD.Load<Texture2D>($"res://assets/sector/sprites/{id}.png");
        }
        return texture;
    }
    protected void Track(Kind kind, V center, float size, int direction, int mask, float phase, Color? tint = null)
    {
        const int frames = 24, tile = 48;
        // Two chevrons per cell, one pixel of travel per atlas frame.
        int frame = (int)(phase * tile) % frames;
        var atlas = Texture(kind == Kind.Fast ? "FastTrack" : "BeltTrack");
        var source = new Rect2(frame * tile, (Math.Max(1, mask) - 1) * tile, tile, tile);
        DrawSetTransform(origin + G(center), direction * Mathf.Pi / 2);
        DrawTextureRectRegion(atlas, new Rect2(-size / 2, -size / 2, size, size), source, tint);
        DrawSetTransform(origin);
    }

    protected void Sprite(string id, V center, float size, float angle = 0, Color? tint = null)
    {
        var texture = Texture(id);
        var half = new Vector2(size / 2, size / 2);
        if (angle != 0) DrawSetTransform(origin + G(center), Mathf.DegToRad(angle));
        DrawTextureRect(texture, new Rect2((angle == 0 ? G(center) : Vector2.Zero) - half, half * 2), false, tint ?? White);
        if (angle != 0) DrawSetTransform(origin);
    }

    protected void Line(V a, V b, float width, Color color) => DrawLine(G(a), G(b), color, width);
    protected void Ring(V p, float radius, Color color) => DrawCircle(G(p), radius, color, false, 1);
    protected void Disc(V p, float radius, Color color) => DrawCircle(G(p), radius, color);
    protected void Fill(V p, V size, Color c) => DrawRect(new Rect2(G(p), G(size)), c);
    protected void Outline(Rect2 rect, float width, Color c) => DrawRect(rect.Grow(-width / 2), c, false, width);
    protected void Box(Rect2 rect, Color fill, float alpha = 1)
    {
        DrawRect(rect, WithAlpha(fill, alpha));
        Outline(rect, 1, WithAlpha(Rgb(0, 220, 200, 90), alpha));
    }
    protected void Box(float x, float y, float w, float h) => Box(new Rect2(x, y, w, h), Panel);

    // The reference uses a 64px font atlas, a 29px advance and one extra pixel
    // between characters. Keep fractional positions instead of rounding font sizes.
    protected static V Measure(string value, float size) => new(Math.Max(0, value.Length * (29 * size * .75f / 64 + 1) - 1), size * .75f);
    protected void Text(string value, float x, float y, float size = 26, Color? color = null)
    {
        float height = size * .75f;
        float scale = height / 64;
        DrawSetTransform(origin + new Vector2(x, y), 0, new Vector2(scale, scale));
        float left = 0;
        foreach (char ch in value)
        {
            if (ch != ' ') DrawChar(font, new(left, 49), ch.ToString(), 48, color ?? White);
            left += 29 + 1 / scale;
        }
        DrawSetTransform(origin);
    }

    protected void Snow(float amount, float time)
    {
        for (int i = 0; i < (int)(amount * 360); i++)
        {
            float x = (i * 271.31f + time * (25 + amount * 100)) % 1920;
            float y = (i * 163.1f + time * (45 + i % 80)) % 1080;
            Line(new(x, y), new(x + amount * 6, y + 4), 1 + i % 3, Rgb(226, 248, 255, 140));
        }
    }
}
