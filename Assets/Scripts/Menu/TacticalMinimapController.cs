using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using FactionCommand.Core;
using FactionCommand.Turns;
using FactionCommand.Units;
using FactionCommand.World;

namespace FactionCommand.Menu
{
    /// <summary>
    /// Bottom-left interactive Tactical Minimap (Pass 2 Part F6):
    ///   - Shows the entire fixed walled map (Part C1/C2) in a single texture
    ///   - Fog states: Visible (full biome color), Explored (dimmed grey), Unexplored (dark shroud)
    ///   - Faint overlays for active Weather Fronts and Jet Streams
    ///   - Team units/buildings in team color; enemy units ONLY where currently visible
    ///   - Live camera viewport rectangle outline
    ///   - Left-click / drag jumps camera; Right-click issues move order to selected units
    /// </summary>
    public sealed class TacticalMinimapController : MonoBehaviour, IPointerDownHandler, IDragHandler
    {
        private const int TexSize = 144;

        private RawImage _image;
        private Texture2D _tex;
        private Color32[] _baseTerrainPixels;
        private Color32[] _framePixels;
        private long _cachedSeed = long.MinValue;
        private WorldBiomePreset _cachedPreset = (WorldBiomePreset)(-1);
        private MapSizePreset _cachedSize = (MapSizePreset)(-1);
        private float _nextRefreshTime;

        private InfiniteHexWorld _world;
        private WarTableBackdrop _backdrop;
        private RectTransform _rt;

        public void Initialize(RawImage targetImage, InfiniteHexWorld world, WarTableBackdrop backdrop)
        {
            _image = targetImage;
            _rt = targetImage.rectTransform;
            _world = world;
            _backdrop = backdrop;

            _tex = new Texture2D(TexSize, TexSize, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp
            };
            _baseTerrainPixels = new Color32[TexSize * TexSize];
            _framePixels = new Color32[TexSize * TexSize];
            _image.texture = _tex;
            _image.raycastTarget = true;
        }

        private void RebuildBaseTerrain()
        {
            if (_world == null || !HexMath.ActiveMapBounds.enabled) return;
            _cachedSeed = _world.ActiveSeed;
            _cachedPreset = _world.ActivePreset;
            _cachedSize = GameSettings.ActiveMapSize;

            MapBounds b = HexMath.ActiveMapBounds;
            for (int py = 0; py < TexSize; py++)
            {
                float v = (py + 0.5f) / TexSize;
                for (int px = 0; px < TexSize; px++)
                {
                    float u = (px + 0.5f) / TexSize;
                    b.UvToWorld(u, v, out float wx, out float wz);
                    Vector2Int h = HexMath.WorldToHex(new Vector3(wx, 0f, wz));
                    Color c = b.ContainsHex(h.x, h.y)
                        ? FactionCommandPalette.MinimapBiomeColor((int)HexMath.SampleTile(_world.ActiveSeed, _world.ActivePreset, h.x, h.y).Biome)
                        : FactionCommandPalette.HexBorderWall;
                    _baseTerrainPixels[py * TexSize + px] = c;
                }
            }
        }

        private void Update()
        {
            if (_world == null || !_world.IsWorldActive || _tex == null) return;
            if (!HexMath.ActiveMapBounds.enabled) return;

            if (_cachedSeed != _world.ActiveSeed || _cachedPreset != _world.ActivePreset || _cachedSize != GameSettings.ActiveMapSize)
                RebuildBaseTerrain();

            if (Time.unscaledTime < _nextRefreshTime) return;
            _nextRefreshTime = Time.unscaledTime + 0.18f;
            RedrawLiveFrame();
        }

        public void ForceRefresh()
        {
            _nextRefreshTime = 0f;
            if (_world != null && _world.IsWorldActive && HexMath.ActiveMapBounds.enabled)
                RedrawLiveFrame();
        }

        private void RedrawLiveFrame()
        {
            MapBounds b = HexMath.ActiveMapBounds;
            HexFogOfWarSystem fog = _world.Fog;
            WeatherAndWindSystem wx = _world.Weather;

            Color32 cShroud = FactionCommandPalette.FogShroud;
            Color32 cWall = FactionCommandPalette.HexBorderTrim;
            Color32 cView = FactionCommandPalette.MinimapViewport;
            Color32 cFriendly = FactionCommandPalette.MinimapFriendly;
            Color32 cEnemy = FactionCommandPalette.MinimapEnemy;
            Color32 cJet = FactionCommandPalette.WindCurrent;

            for (int py = 0; py < TexSize; py++)
            {
                float v = (py + 0.5f) / TexSize;
                for (int px = 0; px < TexSize; px++)
                {
                    int idx = py * TexSize + px;
                    if (px < 2 || px >= TexSize - 2 || py < 2 || py >= TexSize - 2)
                    {
                        _framePixels[idx] = cWall;
                        continue;
                    }

                    float u = (px + 0.5f) / TexSize;
                    b.UvToWorld(u, v, out float worldX, out float worldZ);
                    Vector2Int h = HexMath.WorldToHex(new Vector3(worldX, 0f, worldZ));
                    HexVisibilityState vis = fog != null ? fog.GetVisibility(h.x, h.y) : HexVisibilityState.Visible;

                    if (vis == HexVisibilityState.Unexplored)
                    {
                        _framePixels[idx] = cShroud;
                        continue;
                    }

                    Color32 baseCol = _baseTerrainPixels[idx];
                    if (vis == HexVisibilityState.Explored)
                    {
                        baseCol = new Color32((byte)(baseCol.r * 0.42f), (byte)(baseCol.g * 0.42f), (byte)(baseCol.b * 0.46f), 255);
                    }
                    else if (wx != null && wx.IsActive)
                    {
                        // Faint overlay for active weather fronts & jet stream lanes
                        WeatherFrontKind fk = wx.GetFrontAt(h.x, h.y);
                        if (fk != WeatherFrontKind.Clear)
                            baseCol = Color32.Lerp(baseCol, FactionCommandPalette.WeatherRain, 0.24f);
                        if (wx.JetStream != null && wx.JetStream.Contains(worldX, worldZ))
                            baseCol = Color32.Lerp(baseCol, cJet, 0.22f);
                    }
                    _framePixels[idx] = baseCol;
                }
            }

            // Draw built structures on explored/visible tiles
            if (_world.Bases != null)
            {
                IReadOnlyList<PlacedBuilding> blds = _world.Bases.Buildings;
                for (int i = 0; i < blds.Count; i++)
                {
                    PlacedBuilding pb = blds[i];
                    if (pb == null) continue;
                    if (fog != null && fog.GetVisibility(pb.hex.q, pb.hex.r) == HexVisibilityState.Unexplored && pb.teamId != InfiniteHexWorld.LocalTeamId)
                        continue;
                    PlotHexDot(pb.hex.q, pb.hex.r, pb.teamId == InfiniteHexWorld.LocalTeamId ? cFriendly : cEnemy, 1);
                }
            }

            // Draw units (friendly always; enemies ONLY where Visible!)
            for (int i = 0; i < _world.Units.Count; i++)
            {
                TacticalUnitController u = _world.Units[i];
                if (u == null || u.CurrentWounds <= 0) continue;
                bool mine = u.TeamId == InfiniteHexWorld.LocalTeamId;
                if (!mine && fog != null && fog.GetVisibility(u.AnchorHex.x, u.AnchorHex.y) != HexVisibilityState.Visible)
                    continue;
                PlotHexDot(u.AnchorHex.x, u.AnchorHex.y, mine ? cFriendly : cEnemy, 2);
            }

            // Draw live camera viewport rectangle outline
            if (_backdrop != null)
            {
                Rect r = _backdrop.GetCameraViewWorldRect();
                b.NormalizedUV(r.xMin, r.yMin, out float u0, out float v0);
                b.NormalizedUV(r.xMax, r.yMax, out float u1, out float v1);
                int x0 = Mathf.Clamp(Mathf.RoundToInt(u0 * (TexSize - 1)), 2, TexSize - 3);
                int y0 = Mathf.Clamp(Mathf.RoundToInt(v0 * (TexSize - 1)), 2, TexSize - 3);
                int x1 = Mathf.Clamp(Mathf.RoundToInt(u1 * (TexSize - 1)), 2, TexSize - 3);
                int y1 = Mathf.Clamp(Mathf.RoundToInt(v1 * (TexSize - 1)), 2, TexSize - 3);
                DrawRectOutline(x0, y0, x1, y1, cView);
            }

            _tex.SetPixels32(_framePixels);
            _tex.Apply(false);
        }

        private void PlotHexDot(int q, int r, Color32 col, int radiusPx)
        {
            Vector3 wp = HexMath.HexToWorld(q, r, 0f);
            HexMath.ActiveMapBounds.NormalizedUV(wp.x, wp.z, out float u, out float v);
            int cx = Mathf.RoundToInt(u * (TexSize - 1));
            int cy = Mathf.RoundToInt(v * (TexSize - 1));
            for (int dy = -radiusPx + 1; dy < radiusPx; dy++)
            {
                for (int dx = -radiusPx + 1; dx < radiusPx; dx++)
                {
                    int px = cx + dx, py = cy + dy;
                    if (px >= 2 && px < TexSize - 2 && py >= 2 && py < TexSize - 2)
                        _framePixels[py * TexSize + px] = col;
                }
            }
        }

        private void DrawRectOutline(int x0, int y0, int x1, int y1, Color32 col)
        {
            int lx = Mathf.Min(x0, x1), rx = Mathf.Max(x0, x1);
            int by = Mathf.Min(y0, y1), ty = Mathf.Max(y0, y1);
            for (int x = lx; x <= rx; x++)
            {
                _framePixels[by * TexSize + x] = col;
                _framePixels[ty * TexSize + x] = col;
            }
            for (int y = by; y <= ty; y++)
            {
                _framePixels[y * TexSize + lx] = col;
                _framePixels[y * TexSize + rx] = col;
            }
        }

        public void OnPointerDown(PointerEventData eventData) => HandlePointer(eventData, isClick: true);
        public void OnDrag(PointerEventData eventData)
        {
            if (eventData.button == PointerEventData.InputButton.Left)
                HandlePointer(eventData, isClick: false);
        }

        private void HandlePointer(PointerEventData eventData, bool isClick)
        {
            if (_rt == null || _world == null || !HexMath.ActiveMapBounds.enabled) return;
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(_rt, eventData.position, eventData.pressEventCamera, out Vector2 local))
                return;
            Rect rect = _rt.rect;
            float u = Mathf.Clamp01((local.x - rect.x) / Mathf.Max(1f, rect.width));
            float v = Mathf.Clamp01((local.y - rect.y) / Mathf.Max(1f, rect.height));
            HexMath.ActiveMapBounds.UvToWorld(u, v, out float wx, out float wz);
            Vector3 worldPos = new Vector3(wx, 0f, wz);

            if (eventData.button == PointerEventData.InputButton.Left)
            {
                _backdrop?.FocusBattleCamera(worldPos);
            }
            else if (eventData.button == PointerEventData.InputButton.Right && isClick)
            {
                Vector2Int hex = HexMath.WorldToHex(worldPos);
                if (HexMath.ActiveMapBounds.ContainsHex(hex.x, hex.y))
                    _world.IssueGroupMoveOrder(hex);
            }
        }
    }
}
