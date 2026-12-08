using UnityEngine;
using UnityEngine.Rendering;

namespace FactionCommand.Core
{
    /// <summary>
    /// Single source of truth for all colors and URP material creation across FactionCommand.
    /// Clones serialized URP Lit template materials from Assets/Resources/ so Unity never strips
    /// Universal Render Pipeline/Lit (or its _EMISSION variant) in standalone Windows builds.
    /// </summary>
    public static class FactionCommandPalette
    {
        public static readonly Color CosmicAbyss    = Hex("#060A12");
        public static readonly Color VoidInk        = Hex("#0B111C");
        public static readonly Color WarboardSlate  = Hex("#16202E");
        public static readonly Color CommandSteel   = Hex("#1D2939");
        public static readonly Color PanelRaised    = Hex("#28394F");

        // Halo: Reach steel-blue & ice highlights + Universe at War brass & tactical teal
        public static readonly Color HaloBlue       = Hex("#4DA8FF");
        public static readonly Color HaloIce        = Hex("#C4E4FF");
        public static readonly Color AtmosphereRim  = Hex("#1F6DC4");
        public static readonly Color BrassGold      = Hex("#D49B35");
        public static readonly Color BrassBright    = Hex("#F2C265");
        public static readonly Color BrassDeep      = Hex("#8C6318");
        public static readonly Color TacticalTeal   = Hex("#2AD4C5");
        public static readonly Color TealDim        = Hex("#155E63");

        public static readonly Color IvoryLight     = Hex("#E8EEF5");
        public static readonly Color MutedAsh       = Hex("#8D9EB3");
        public static readonly Color SignalCrimson  = Hex("#D64545");
        public static readonly Color ConfirmEmerald = Hex("#42C87A");

        // Scene lighting & orbital environment
        public static readonly Color KeyLightWarm        = Hex("#FFE9CC");
        public static readonly Color AmbientSky          = Hex("#24456E");
        public static readonly Color AmbientEquator      = Hex("#19283D");
        public static readonly Color AmbientGround       = Hex("#0E141F");
        public static readonly Color FogTint             = Hex("#091220");
        public static readonly Color BattleAmbientSky    = Hex("#7899C4");
        public static readonly Color BattleAmbientEquator= Hex("#526A85");
        public static readonly Color BattleAmbientGround = Hex("#313B4A");
        public static readonly Color BattleFogHorizon    = Hex("#9CB6D1");
        public static readonly Color BattleHorizonMist   = Hex("#9CB6D1");
        public static readonly Color BattleSkyZenith     = Hex("#487AB5");
        public static readonly Color BattleFogShroud     = Hex("#8AA2BC");
        public static readonly Color BattleFogExplored   = Hex("#536880");
        public static readonly Color HexNaturalPath      = Hex("#A68966");

        // Planet, terrain & miniature roles
        public static readonly Color PlanetOcean    = Hex("#143558");
        public static readonly Color PlanetLand     = Hex("#2E5C6B");
        public static readonly Color PlanetCloud    = Hex("#9AC7E8");
        public static readonly Color TerrainStone   = Hex("#364254");
        public static readonly Color TerrainTrim    = Hex("#516278");
        public static readonly Color SquadAlpha     = Hex("#3B84C4");
        public static readonly Color SquadBeta      = Hex("#C44B3B");

        // Heroscape-inspired infinite hex terrain biome palette
        public static readonly Color HexWater       = Hex("#3A66B8");
        public static readonly Color HexWaterGlow   = Hex("#1D3D7A");
        public static readonly Color HexSandTop     = Hex("#C49654");
        public static readonly Color HexSandWall    = Hex("#8F6735");
        public static readonly Color HexGrassTop    = Hex("#5F7C37");
        public static readonly Color HexGrassRich   = Hex("#4C6B2A");
        public static readonly Color HexEarthWall   = Hex("#5E4429");
        public static readonly Color HexRockTop     = Hex("#666E77");
        public static readonly Color HexRockWall    = Hex("#434A52");
        public static readonly Color HexSnowTop     = Hex("#DCE6F0");
        public static readonly Color HexPineDark    = Hex("#2F5A24");
        public static readonly Color HexPineLight   = Hex("#5CA032");
        public static readonly Color HexTreeTrunk   = Hex("#4E3722");
        public static readonly Color HexForestBase  = Hex("#1E5D50");
        public static readonly Color HexRavineFloor = Hex("#947B63");
        public static readonly Color HexRavineWall  = Hex("#B0825A");
        public static readonly Color HexDuneGold    = Hex("#D8A85A");
        public static readonly Color HexDeepOcean   = Hex("#0E3056");
        public static readonly Color HexSwampTop    = Hex("#3B5232");
        public static readonly Color HexBadlandsTop = Hex("#A45735");
        public static readonly Color HexBadlandsWall= Hex("#6D3520");
        public static readonly Color HexVolcanoRock = Hex("#221D21");
        public static readonly Color HexLavaGlow    = Hex("#FF5514");
        public static readonly Color HexFrozenIce   = Hex("#9BD4F0");
        public static readonly Color HexTunnelEarth = Hex("#6B4E31");
        // Pass 1 Extended Biome & Structural Palette
        public static readonly Color HexMeadowTop     = Hex("#6D9B45");
        public static readonly Color HexHillsTop      = Hex("#768C48");
        public static readonly Color HexPineForestTop = Hex("#3A592B");
        public static readonly Color HexDesertTop     = Hex("#DFC186");
        public static readonly Color HexSavannaTop    = Hex("#B59B4C");
        public static readonly Color HexRiverWater    = Hex("#4284D6");
        public static readonly Color HexLakeWater     = Hex("#2C64AD");
        public static readonly Color HexMarshTop      = Hex("#5B7847");
        public static readonly Color HexCoastBeach    = Hex("#D4B980");
        public static readonly Color HexMangroveTop   = Hex("#2F5A45");
        public static readonly Color HexSnowPlains    = Hex("#E3ECF4");
        public static readonly Color HexTundraTop     = Hex("#9CA8A6");
        public static readonly Color HexTaigaTop      = Hex("#8EB2A4");
        public static readonly Color HexGlacierIce    = Hex("#B2E4FA");
        public static readonly Color HexFrozenLake    = Hex("#8EC5DF");
        public static readonly Color HexMountainTop   = Hex("#5E646E");
        public static readonly Color HexVolcanicSlope = Hex("#362B2B");
        public static readonly Color HexJungleTop     = Hex("#256A36");
        public static readonly Color HexTropicalBeach = Hex("#EBDDBA");
        public static readonly Color HexCoralShallows = Hex("#38BFBA");
        public static readonly Color HexRuinsTop      = Hex("#7E7A72");
        public static readonly Color HexBattleScar    = Hex("#322923");
        public static readonly Color HexCrystalTop    = Hex("#477B9B");
        public static readonly Color HexCrystalGlow   = Hex("#48F0E8");
        public static readonly Color HexFarmlandTop   = Hex("#786538");
        public static readonly Color HexBorderWall    = Hex("#1C222D");
        public static readonly Color HexBorderTrim    = Hex("#9A752E");
        public static readonly Color HexBridgeDeck    = Hex("#7A5635");
        public static readonly Color MinimapFriendly  = Hex("#4DA8FF");
        public static readonly Color MinimapEnemy     = Hex("#E34E4E");
        public static readonly Color MinimapViewport  = Hex("#F2C265");
        public static readonly Color WeatherThunder   = Hex("#4A5C88");
        public static readonly Color WeatherHail      = Hex("#B9DCF2");
        public static readonly Color WeatherBlizzard  = Hex("#F0F6FC");
        public static readonly Color WeatherFogTint   = Hex("#9EB0BE");
        public static readonly Color WeatherHeatTint  = Hex("#F58833");
        public static readonly Color WeatherAshTint   = Hex("#5E5250");
        public static readonly Color BldConcrete     = Hex("#8E959E");
        public static readonly Color BldSteelDark    = Hex("#3C4654");
        public static readonly Color BldBrickRed     = Hex("#9E4632");
        public static readonly Color CoverSandbagTan = Hex("#BEA36E");
        public static readonly Color CoverTimberLog  = Hex("#6E492A");
        public static readonly Color BldWindowGlow   = Hex("#F5BD4E");
        public static readonly Color BldHazardYellow = Hex("#DCA02C");
        public static readonly Color SeasonSpringGrass = Hex("#6B9642");
        public static readonly Color SeasonSummerGrass = Hex("#5D8234");
        public static readonly Color SeasonFallGrass   = Hex("#9B7238");
        public static readonly Color SeasonWinterGrass = Hex("#B9C7D4");
        public static readonly Color SeasonSpringPine  = Hex("#3C7D2E");
        public static readonly Color SeasonFallPineA   = Hex("#C45824");
        public static readonly Color SeasonFallPineB   = Hex("#D9942A");
        public static readonly Color SeasonWinterPine  = Hex("#8FA9B8");
        public static readonly Color TsunamiFoam       = Hex("#4FE0E8");
        public static readonly Color HurricaneFunnel   = Hex("#667A8C");
        public static readonly Color TornadoFunnel     = Hex("#3E4650");
        public static readonly Color TornadoDebris     = Hex("#6B5536");
        public static readonly Color FogShroud      = Hex("#141D2B");
        public static readonly Color FogExplored    = Hex("#243247");
        public static readonly Color SmogCloud      = Hex("#565B60");
        public static readonly Color WeatherRain    = Hex("#7FB6E6");
        public static readonly Color WeatherSand    = Hex("#D9A862");
        public static readonly Color WeatherSnow    = Hex("#E6F2FF");
        public static readonly Color WindCurrent    = Hex("#5BE8E0");
        public static readonly Color XRayGridAmber  = Hex("#F0A83C");
        public static readonly Color XRaySurfaceDim = Hex("#141A24");
        public static readonly Color OrbitalGrid    = Hex("#36A8E8");
        public static readonly Color SatSolarBlue   = Hex("#1D5FA8");
        public static readonly Color SpaceJunkMetal = Hex("#6E7682");
        public static readonly Color AsteroidRock   = Hex("#49444D");

        // Translucent Halo: Reach UI glass roles
        public static readonly Color ReachRailBg    = WithAlpha(VoidInk, 0.82f);
        public static readonly Color UiPanelScrim   = WithAlpha(VoidInk, 0.86f);
        public static readonly Color UiCardFill     = WithAlpha(CommandSteel, 0.82f);
        public static readonly Color UiCardHover    = WithAlpha(PanelRaised, 0.94f);
        public static readonly Color UiBorderTeal   = WithAlpha(HaloBlue, 0.42f);
        public static readonly Color UiBorderBrass  = WithAlpha(BrassGold, 0.68f);
        public static readonly Color UiOverlayDim   = WithAlpha(CosmicAbyss, 0.78f);
        public static readonly Color UiTransparent  = WithAlpha(VoidInk, 0f);

        private static Material _cachedLitTemplate;
        private static Material _cachedEmissiveTemplate;
        private static Material _cachedBumpTemplate;

        public static Color Hex(string hex)
        {
            if (ColorUtility.TryParseHtmlString(hex, out Color c)) return c;
            return new Color(0.5f, 0.5f, 0.5f, 1f);
        }

        public static Color WithAlpha(Color c, float a) => new Color(c.r, c.g, c.b, a);

        /// <summary>
        /// Creates a URP Lit material by cloning baked Resources template materials so shaders are guaranteed
        /// to survive Unity's build shader stripping (no pink materials in standalone players).
        /// </summary>
        public static Material CreateUrpLit(string name, Color baseColor, float metallic = 0.15f, float smoothness = 0.35f, Color? emission = null)
        {
            bool wantsEmission = emission.HasValue;
            Material template = wantsEmission ? LoadEmissiveTemplate() : LoadLitTemplate();
            Material mat;

            if (template != null)
            {
                mat = new Material(template);
            }
            else
            {
                RenderPipelineAsset rp = GraphicsSettings.currentRenderPipeline;
                if (rp != null && rp.defaultMaterial != null)
                {
                    mat = new Material(rp.defaultMaterial);
                }
                else
                {
                    Shader shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Sprites/Default");
                    if (shader == null)
                    {
                        Debug.LogError("[FactionCommandPalette] Could not resolve a valid URP Lit shader.");
                        return null;
                    }
                    mat = new Material(shader);
                }
            }

            mat.name = name;
            if (mat.HasProperty("_Surface")) mat.SetFloat("_Surface", 0f);
            if (mat.HasProperty("_ZWrite")) mat.SetFloat("_ZWrite", 1f);
            if (mat.HasProperty("_Cull")) mat.SetFloat("_Cull", 2f);
            mat.renderQueue = 2000;
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", baseColor);
            if (mat.HasProperty("_Color")) mat.SetColor("_Color", baseColor);
            if (mat.HasProperty("_Metallic")) mat.SetFloat("_Metallic", metallic);
            if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", smoothness);
            if (wantsEmission && mat.HasProperty("_EmissionColor"))
            {
                mat.EnableKeyword("_EMISSION");
                mat.SetColor("_EmissionColor", emission.Value);
            }
            return mat;
        }

        /// <summary>
        /// Creates a textured URP Lit PBR material (Albedo + Tangent Normal Map) by cloning baked Resources
        /// template materials so _NORMALMAP and _BASEMAP variants survive Unity build shader stripping.
        /// </summary>
        public static Material CreateUrpLitTextured(string name, Color tint, string albedoResource, string normalResource,
            float metallic = 0.05f, float smoothness = 0.25f, float bumpScale = 0.9f, float tiling = 1f, Color? emission = null)
        {
            Texture2D albedo = string.IsNullOrEmpty(albedoResource) ? null : Resources.Load<Texture2D>(albedoResource);
            Texture2D normal = string.IsNullOrEmpty(normalResource) ? null : Resources.Load<Texture2D>(normalResource);

            Material template = (normal != null && !emission.HasValue) ? LoadBumpTemplate()
                              : (emission.HasValue ? LoadEmissiveTemplate() : LoadLitTemplate());
            Material mat = template != null ? new Material(template) : CreateUrpLit(name, tint, metallic, smoothness, emission);
            if (mat == null) return null;

            mat.name = name;
            if (mat.HasProperty("_Surface")) mat.SetFloat("_Surface", 0f);
            if (mat.HasProperty("_ZWrite")) mat.SetFloat("_ZWrite", 1f);
            if (mat.HasProperty("_Cull")) mat.SetFloat("_Cull", 2f);
            mat.renderQueue = 2000;
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", tint);
            if (mat.HasProperty("_Metallic")) mat.SetFloat("_Metallic", metallic);
            if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", smoothness);

            if (albedo != null && mat.HasProperty("_BaseMap"))
            {
                mat.SetTexture("_BaseMap", albedo);
                mat.SetTextureScale("_BaseMap", new Vector2(tiling, tiling));
            }
            if (normal != null && mat.HasProperty("_BumpMap"))
            {
                mat.EnableKeyword("_NORMALMAP");
                mat.SetTexture("_BumpMap", normal);
                mat.SetTextureScale("_BumpMap", new Vector2(tiling, tiling));
                if (mat.HasProperty("_BumpScale")) mat.SetFloat("_BumpScale", bumpScale);
            }
            if (emission.HasValue && mat.HasProperty("_EmissionColor"))
            {
                mat.EnableKeyword("_EMISSION");
                mat.SetColor("_EmissionColor", emission.Value);
            }
            return mat;
        }

        private static Material LoadLitTemplate()
        {
            if (_cachedLitTemplate == null)
                _cachedLitTemplate = Resources.Load<Material>("FC_UrpLitBase");
            return _cachedLitTemplate;
        }

        private static Material LoadEmissiveTemplate()
        {
            if (_cachedEmissiveTemplate == null)
                _cachedEmissiveTemplate = Resources.Load<Material>("FC_UrpLitEmissive");
            return _cachedEmissiveTemplate ?? LoadLitTemplate();
        }

        private static Material LoadBumpTemplate()
        {
            if (_cachedBumpTemplate == null)
                _cachedBumpTemplate = Resources.Load<Material>("FC_UrpLitBump");
            return _cachedBumpTemplate ?? LoadLitTemplate();
        }

        public static Color MinimapBiomeColor(int biomeId)
        {
            switch (biomeId)
            {
                case 0:  return HexWater;
                case 1:  return HexSandTop;
                case 2:  return HexGrassTop;
                case 3:  return HexPineDark;
                case 4:  return HexRockTop;
                case 5:  return HexSnowTop;
                case 6:  return HexRavineFloor;
                case 7:  return HexDuneGold;
                case 8:  return HexDeepOcean;
                case 9:  return HexSwampTop;
                case 10: return HexBadlandsTop;
                case 11: return HexVolcanoRock;
                case 12: return HexLavaGlow;
                case 13: return HexFrozenIce;
                case 14: return HexMeadowTop;
                case 15: return HexHillsTop;
                case 16: return HexPineForestTop;
                case 17: return HexDesertTop;
                case 18: return HexSavannaTop;
                case 19: return HexRiverWater;
                case 20: return HexLakeWater;
                case 21: return HexMarshTop;
                case 22: return HexCoastBeach;
                case 23: return HexMangroveTop;
                case 24: return HexSnowPlains;
                case 25: return HexTundraTop;
                case 26: return HexTaigaTop;
                case 27: return HexGlacierIce;
                case 28: return HexFrozenLake;
                case 29: return HexMountainTop;
                case 30: return HexVolcanicSlope;
                case 31: return HexJungleTop;
                case 32: return HexTropicalBeach;
                case 33: return HexCoralShallows;
                case 34: return HexRuinsTop;
                case 35: return HexBattleScar;
                case 36: return HexCrystalGlow;
                case 37: return HexFarmlandTop;
                default: return HexGrassTop;
            }
        }
    }
}
