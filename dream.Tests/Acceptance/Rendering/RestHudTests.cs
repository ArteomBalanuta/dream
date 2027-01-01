using Dream.Rendering.Hud;
using Dream.Rendering.Ui;
using Dream.Rendering.Ui.Panels;
using Dream.Tests.Support;
using OpenTK.Mathematics;
using SixLabors.ImageSharp.PixelFormats;
using Xunit;

namespace Dream.Tests.Acceptance.Rendering;

// The status bar alone, and the inventory and character windows with it, drawn on the CPU from the shipped atlas and
// fonts. The bag is empty: item icons change with the new items and are no change of the HUD.
public sealed class RestHudTests
{
    private const int Width = 1440;

    private const int Height = 1024;

    private sealed class NoActions : IHudActions
    {
        public void Inventory(InventoryHudAction action)
        {
        }

        public void CloseInventory()
        {
        }
    }

    [AcceptanceFact("R196")]
    public void HudLooksAsToday()
    {
        var measured = new List<(string, byte[])>
        {
            ("bar", Draw(windows: false)),
            ("inventory-and-character", Draw(windows: true)),
        };

        RestTiles.Check("R196", nameof(RestHudValues), RestHudValues.Recorded, measured);
    }

    private static byte[] Draw(bool windows)
    {
        InventoryUiState.Reset();
        ClassicHud.Reset();
        var status = new HudStatusSnapshot(
            CurrentHealth: 73, MaxHealth: 120, InteractionMode: default, MinDamage: 5, MaxDamage: 9, Strength: 14,
            AttackSpeed: 1.2f, Vitality: 14, Level: 7, Experience: 4210, ExperienceToNextLevel: 6500,
            BaseStrength: 12, BaseAttackSpeed: 1f, BaseVitality: 14, Armor: 10, CurrentMana: 30, MaxMana: 70,
            MagicMinDamage: 3, MagicMaxDamage: 12);
        var view = new HudView
        {
            InventoryOpen = windows,
            Status = status,
            HealthLevel = .6f,
            ManaLevel = .4f,
        };
        view.StatRows = CharacterPanelModel.BuildStatRows(status);
        view.Sheet = CharacterSheetModel.Build(status);

        (UiGlyphTable glyphs, UiTexturePixels font) = RealFont.Get();
        UiSoftwareCompositor canvas = HudPreview.Render(
            "rest-of-picture", Width, Height,
            (batch, sprites, layout) =>
            {
                var router = new UiInputRouter();
                router.BeginFrame(new UiPointer(Vector2.Zero, false, false, false));
                ClassicHud.Build(batch, router, view, in layout, sprites, new NoActions());
                router.EndFrame();
            },
            glyphs: glyphs, fontPage: font);

        var rgb = new byte[Width * Height * 3];
        for (int y = 0; y < Height; y++)
        {
            for (int x = 0; x < Width; x++)
            {
                Rgba32 pixel = canvas.GetRgba(x, y);
                int at = ((y * Width) + x) * 3;
                rgb[at] = pixel.R;
                rgb[at + 1] = pixel.G;
                rgb[at + 2] = pixel.B;
            }
        }

        return RestTiles.Means(rgb, Width, Height);
    }
}
