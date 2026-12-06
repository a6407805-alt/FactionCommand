using UnityEngine;
using UnityEngine.Rendering;

namespace FactionCommand.Core
{
    /// <summary>
    /// Single source of truth for all colors and URP material creation across FactionCommand.
    /// Art Bible: Dark gunmetal slate war-room surfaces accented with forged brass gold and holographic tactical teal,
    /// lit by warm overhead table lamps against cool slate shadows.
    /// </summary>
    public static class FactionCommandPalette
    {
        public static readonly Color VoidInk        = Hex("#0D1118");
        public static readonly Color WarboardSlate  = Hex("#1A2029");
        public static readonly Color CommandSteel   = Hex("#232B36");
        public static readonly Color PanelRaised    = Hex("#2D3746");
        public static readonly Color BrassGold      = Hex("#D49B35");
        public static readonly Color BrassBright    = Hex("#F0BE63");
        public static readonly Color BrassDeep      = Hex("#8E6418");
        public static readonly Color TacticalTeal   = Hex("#2AD4C5");
        public static readonly Color TealDim        = Hex("#186B66");
        public static readonly Color IvoryLight     = Hex("#E4DFD3");
        public static readonly Color MutedAsh       = Hex("#8A96A8");
        public static readonly Color SignalCrimson  = Hex("#D64545");
        public static readonly Color ConfirmEmerald = Hex("#42C87A");

        // Scene lighting & environment tones
        public static readonly Color KeyLightWarm   = Hex("#FFEAD0");
        public static readonly Color AmbientSky     = Hex("#2A3B52");
        public static readonly Color AmbientEquator = Hex("#1F2631");
        public static readonly Color AmbientGround  = Hex("#151210");
        public static readonly Color FogTint        = Hex("#121720");

        // Tabletop terrain & miniature roles
        public static readonly Color TerrainStone   = Hex("#363E4A");
        public static readonly Color TerrainTrim    = Hex("#4A5362");
        public static readonly Color SquadAlpha     = Hex("#3D82B8");
        public static readonly Color SquadBeta      = Hex("#B8453D");

        // Translucent UI roles
        public static readonly Color UiPanelScrim   = WithAlpha(VoidInk, 0.88f);
        public static readonly Color UiCardFill     = WithAlpha(CommandSteel, 0.90f);
        public static readonly Color UiCardHover    = WithAlpha(PanelRaised, 0.96f);
        public static readonly Color UiBorderTeal   = WithAlpha(TacticalTeal, 0.38f);
        public static readonly Color UiBorderBrass  = WithAlpha(BrassGold, 0.65f);
        public static readonly Color UiOverlayDim   = WithAlpha(VoidInk, 0.72f);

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
