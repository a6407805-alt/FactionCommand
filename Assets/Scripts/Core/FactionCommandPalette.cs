using UnityEngine;
using UnityEngine.Rendering;

namespace FactionCommand.Core
{
    /// <summary>
    /// Single source of truth for all colors and URP material creation across FactionCommand.
    /// Art Bible: Halo / Universe at War orbital command deck — deep cosmic slate and luminous cyan-blue
    /// atmospheric horizons paired with forged brass gold and holographic tactical teal.
    /// </summary>
    public static class FactionCommandPalette
    {
        public static readonly Color CosmicAbyss    = Hex("#060A12");
        public static readonly Color VoidInk        = Hex("#0B111C");
        public static readonly Color WarboardSlate  = Hex("#16202E");
        public static readonly Color CommandSteel   = Hex("#1D2939");
        public static readonly Color PanelRaised    = Hex("#28394F");

        // Halo-inspired luminous accents + Universe at War metallic brass & teal
        public static readonly Color HaloBlue       = Hex("#4DA8FF");
        public static readonly Color HaloIce        = Hex("#B8E1FF");
        public static readonly Color AtmosphereRim  = Hex("#1F6DC4");
        public static readonly Color BrassGold      = Hex("#D49B35");
        public static readonly Color BrassBright    = Hex("#F2C265");
        public static readonly Color BrassDeep      = Hex("#8C6318");
        public static readonly Color TacticalTeal   = Hex("#2AD4C5");
        public static readonly Color TealDim        = Hex("#155E63");

        public static readonly Color IvoryLight     = Hex("#E8EEF5");
        public static readonly Color MutedAsh       = Hex("#8899AE");
        public static readonly Color SignalCrimson  = Hex("#D64545");
        public static readonly Color ConfirmEmerald = Hex("#42C87A");

        // Scene lighting & orbital environment
        public static readonly Color KeyLightWarm   = Hex("#FFE9CC");
        public static readonly Color AmbientSky     = Hex("#1E3A5F");
        public static readonly Color AmbientEquator = Hex("#162336");
        public static readonly Color AmbientGround  = Hex("#0D1119");
        public static readonly Color FogTint        = Hex("#08101C");

        // Planet, terrain & miniature roles
        public static readonly Color PlanetOcean    = Hex("#132D4A");
        public static readonly Color PlanetLand     = Hex("#294D5C");
        public static readonly Color PlanetCloud    = Hex("#8CBDE0");
        public static readonly Color TerrainStone   = Hex("#323D4C");
        public static readonly Color TerrainTrim    = Hex("#48576B");
        public static readonly Color SquadAlpha     = Hex("#3B84C4");
        public static readonly Color SquadBeta      = Hex("#C44B3B");

        // Translucent UI roles
        public static readonly Color UiPanelScrim   = WithAlpha(VoidInk, 0.84f);
        public static readonly Color UiCardFill     = WithAlpha(CommandSteel, 0.86f);
        public static readonly Color UiCardHover    = WithAlpha(PanelRaised, 0.94f);
        public static readonly Color UiBorderTeal   = WithAlpha(HaloBlue, 0.42f);
        public static readonly Color UiBorderBrass  = WithAlpha(BrassGold, 0.68f);
        public static readonly Color UiOverlayDim   = WithAlpha(CosmicAbyss, 0.78f);
        public static readonly Color UiTransparent  = WithAlpha(VoidInk, 0f);

        public static Color Hex(string hex)
        {
            if (ColorUtility.TryParseHtmlString(hex, out Color c)) return c;
            return new Color(0.5f, 0.5f, 0.5f, 1f);
        }

        public static Color WithAlpha(Color c, float a) => new Color(c.r, c.g, c.b, a);

        /// <summary>Creates a URP Lit material without relying on Built-in Standard shaders.</summary>
        public static Material CreateUrpLit(string name, Color baseColor, float metallic = 0.15f, float smoothness = 0.35f, Color? emission = null)
        {
            Material mat;
            RenderPipelineAsset rp = GraphicsSettings.currentRenderPipeline;
            if (rp != null && rp.defaultMaterial != null)
            {
                mat = new Material(rp.defaultMaterial);
            }
            else
            {
                Shader shader = Shader.Find("Universal Render Pipeline/Lit");
                if (shader == null)
                {
                    Debug.LogError("[FactionCommandPalette] Could not find Universal Render Pipeline/Lit shader.");
                    return null;
                }
                mat = new Material(shader);
            }

            mat.name = name;
            mat.SetColor("_BaseColor", baseColor);
            if (mat.HasProperty("_Metallic")) mat.SetFloat("_Metallic", metallic);
            if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", smoothness);
            if (emission.HasValue && mat.HasProperty("_EmissionColor"))
            {
                mat.EnableKeyword("_EMISSION");
                mat.SetColor("_EmissionColor", emission.Value);
            }
            return mat;
        }
    }
}
