using System;
using System.Collections.Generic;
using Linghu.Art;
using Linghu.Network;
using UnityEngine;

namespace Linghu.Gameplay
{
    /// <summary>
    /// Renders the real 15x13 2.5D orthographic battlefield at smooth 60Hz+ using pooled SpriteRenderers,
    /// snapshot interpolation, pooled one-shot VFX (cloudburst explosion, placement pulse, kick trails,
    /// rescue/bond_rescue arcs, respawn protection bubble, pickup cues, boss telegraph), and trauma^2 shake.
    /// </summary>
    public sealed class LinghuBattleArenaView : MonoBehaviour
    {
        public const int GridW = 15;
        public const int GridH = 13;

        private struct TimedVfx
        {
            public Vector2 gridPos;
            public float elapsed;
            public float duration;
            public float scale;
            public int layerBias;
            public Color tint;
            public string[] frames;
        }

        public LinghuArtRegistry artRegistry;
        public Camera arenaCamera;
        public bool reduceCameraShake;
        public bool competitiveClarityMode;

        private const float CornerSlideTol = 0.44f;
        private Transform _boardRoot;
        private readonly List<SpriteRenderer> _dynamicPool = new List<SpriteRenderer>(224);
        private int _poolCursor;
        private bool _boardBuilt;
        private bool _arenaVisible;
        private float _animTime;
        private Material _sharedSpriteMat;
        private Material _crispForegroundMat;

        private BattleSnapshotDto _latestSnap;
        private bool _hasSnap;
        private readonly Dictionary<string, Vector2> _interpPlayers = new Dictionary<string, Vector2>();
        private readonly Dictionary<int, Vector2> _interpBubbles = new Dictionary<int, Vector2>();
        private readonly Dictionary<int, Vector2> _interpMinions = new Dictionary<int, Vector2>();
        private readonly Dictionary<string, float> _playerPopTimer = new Dictionary<string, float>();
        private Vector2 _interpBoss;
        private bool _hasBossInterp;

        // Client-side prediction & reconciliation state for local online player
        private string _localUserId = "";
        private string _localMoveDir = "";
        private bool _predictionEnabled;
        private bool _hasPred;
        private Vector2 _predPos;
        private float _predSpeed = 4.2f;
        private readonly bool[,] _predSolid = new bool[GridH, GridW];
        private readonly bool[,] _predBubble = new bool[GridH, GridW];
        private Sprite _trappedBadgeSprite;

        private readonly List<TimedVfx> _activeVfx = new List<TimedVfx>(48);
        private readonly HashSet<string> _seenEvents = new HashSet<string>();
        private int _lastEventTick = -1;

        private float _trauma;
        private float _shakePhase;

        private Sprite _floorSprite;
        private Sprite _arenaMasterSprite;
        private Sprite _courtyardBackdropSprite;
        private Sprite _shadowSprite;
        private SpriteRenderer _courtyardBackdropRenderer;
        private SpriteRenderer _arenaMasterRenderer;
        private Sprite _townWall, _townCrate;
        private Sprite _wallSprite;
        private Sprite _crateSprite;
        private Sprite _bunSprite;
        private Sprite _needleSprite;
        private Sprite _pickupCapSprite;
        private Sprite _pickupPowSprite;
        private Sprite _pickupSpdSprite;
        private Sprite _slimeBaseSprite;
        private Sprite _bossActiveSprite;

        private static readonly string[] BurstExplosionFrames =
        {
            "effects/states/cloudburst-explosion/00.png",
            "effects/states/cloudburst-explosion/01.png",
            "effects/states/cloudburst-explosion/02.png",
            "effects/states/cloudburst-explosion/03.png",
            "effects/states/cloudburst-explosion/04.png",
            "effects/states/cloudburst-explosion/05.png",
            "effects/states/cloudburst-explosion/06.png",
            "effects/states/cloudburst-explosion/07.png"
        };

        private static readonly string[] PlacePulseFrames =
        {
            "effects/spring-bubble-placement-pulse-v1/01-onset.png",
            "effects/spring-bubble-placement-pulse-v1/02-pulse.png",
            "effects/spring-bubble-placement-pulse-v1/03-release.png",
            "effects/spring-bubble-placement-pulse-v1/04-tail.png"
        };

        private static readonly string[] RescuedFrames =
        {
            "effects/spring-player-event-motion-v1/rescued-01-enter.png",
            "effects/spring-player-event-motion-v1/rescued-02-peak.png",
            "effects/spring-player-event-motion-v1/rescued-03-release.png"
        };

        private static readonly string[] DamageFrames =
        {
            "effects/spring-player-event-motion-v1/damage-01-enter.png",
            "effects/spring-player-event-motion-v1/damage-02-peak.png",
            "effects/spring-player-event-motion-v1/damage-03-release.png"
        };

        private static readonly string[] RespawnFrames =
        {
            "effects/states/protection-bubble/00.png",
            "effects/states/protection-bubble/01.png",
            "effects/states/protection-bubble/02.png",
            "effects/states/protection-bubble/03.png",
            "effects/states/protection-bubble/04.png",
            "effects/states/protection-bubble/05.png",
            "effects/states/protection-bubble/06.png",
            "effects/states/protection-bubble/07.png"
        };

        private static readonly string[] BondArcUpperFrames = { "effects/states/rescue-upper-cloud-arc/00.png" };
        private static readonly string[] BondArcLowerFrames = { "effects/states/rescue-lower-cloud-arc/00.png" };

        private void Awake()
        {
            EnsureResources();
        }

        private void EnsureResources()
        {
            // Keep background/shadow sprites on native Sprites-Default; use Xuanming Crisp2DSprite supersampling shader for foreground gameplay art.
            _sharedSpriteMat = null;
            if (_crispForegroundMat == null)
            {
                var sh = Shader.Find("Linghu/Crisp2DSprite");
                if (sh != null)
                {
                    _crispForegroundMat = new Material(sh) { hideFlags = HideFlags.DontSave };
                    _crispForegroundMat.SetFloat("_ForegroundSaturation", 1.07f);
                    _crispForegroundMat.SetFloat("_ForegroundContrast", 1.05f);
                    _crispForegroundMat.SetFloat("_ForegroundBrightness", 1.02f);
                }
            }
            if (_shadowSprite == null)
                _shadowSprite = CreateSoftShadowSprite();
        }

        private static Sprite CreateSoftShadowSprite()
        {
            const int w = 64;
            const int h = 32;
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
            tex.wrapMode = TextureWrapMode.Clamp;
            tex.filterMode = FilterMode.Bilinear;
            var pixels = new Color[w * h];
            for (int y = 0; y < h; y++)
            {
                float ny = (y + 0.5f) / h * 2f - 1f;
                for (int x = 0; x < w; x++)
                {
                    float nx = (x + 0.5f) / w * 2f - 1f;
                    float r2 = nx * nx + ny * ny;
                    float a = r2 >= 1f ? 0f : Mathf.Pow(1f - r2, 1.9f) * 0.34f;
                    // Xuanming 2d-map-linear-camera-and-motion-clarity §6: warm-brown soft grounded contact micro-shadow (never cold cyan-black)
                    pixels[y * w + x] = new Color(0.24f, 0.16f, 0.10f, a);
                }
            }
            tex.SetPixels(pixels);
            tex.Apply(false, true);
            return Sprite.Create(tex, new Rect(0, 0, w, h), new Vector2(0.5f, 0.5f), 64f);
        }

        private void DrawGroundShadow(float gx, float gy, float widthTiles, float yOffsetTiles = 0.36f, float alpha = 1f)
        {
            if (_shadowSprite == null) return;
            var sh = RentDynamic(useCrispForeground: false);
            sh.sprite = _shadowSprite;
            sh.transform.position = GridToWorld(gx, gy + yOffsetTiles);
            sh.transform.localScale = new Vector3(widthTiles, widthTiles, 1f);
            sh.color = new Color(1f, 1f, 1f, alpha);
            sh.sortingOrder = SortOrderForY(gy, -3);
        }

        public void Initialize(LinghuArtRegistry registry, Camera cam)
        {
            EnsureResources();
            artRegistry = registry;
            arenaCamera = cam;
            CacheCoreSprites();
            BuildStaticBoard();
            SetArenaVisible(false);
        }

        public void SetArenaVisible(bool visible)
        {
            _arenaVisible = visible;
            if (_boardRoot != null) _boardRoot.gameObject.SetActive(visible);
            if (!visible)
            {
                _hasSnap = false;
                _activeVfx.Clear();
                _interpPlayers.Clear();
                _interpBubbles.Clear();
                _interpMinions.Clear();
                _playerPopTimer.Clear();
                _hasBossInterp = false;
                _hasPred = false;
                _localMoveDir = "";
                _seenEvents.Clear();
                _lastEventTick = -1;
                _trauma = 0f;
            }
        }

        public void SetLocalControl(string userId, string moveDir, bool enablePrediction)
        {
            _localUserId = userId ?? "";
            _localMoveDir = moveDir ?? "";
            _predictionEnabled = enablePrediction;
            if (!enablePrediction) _hasPred = false;
        }

        public void AddTrauma(float amount)
        {
            if (reduceCameraShake || competitiveClarityMode || amount <= 0f) return;
            _trauma = Mathf.Clamp01(_trauma + amount);
        }

        public const string DesertKey = "maps/desert/pieces/1004-cloud-stone-block.png";
        public const string PigKey = "maps/pig/pieces/9012-wooden-crate-v3.png";

        public void BindCity(Sprite wall, Sprite crate)
        {
            _wallSprite = wall ?? _townWall;
            _crateSprite = crate ?? _townCrate;
        }

        public const string SlimeKey = "maps/exploration/creatures/30000-master-v1.png";
        public const string BossKey = "maps/exploration/creatures/boss-extension/30006-master-v1.png";

        public void BindExpedition(Sprite slime, Sprite boss)
        {
            _slimeBaseSprite = slime;
            _bossActiveSprite = boss;
        }

        private void CacheCoreSprites()
        {
            if (artRegistry == null) return;
            _floorSprite = artRegistry.GetSprite("maps/town/pieces/3002-pavement-light.png");
            _arenaMasterSprite = artRegistry.GetSprite("ui/spring-festival-v1/arena/master-v1.png");
            _courtyardBackdropSprite = artRegistry.GetSprite("ui/spring-festival-v1/courtyard/master-v1.png")
                ?? artRegistry.GetSprite("ui/spring-festival-v6/lobby_room_bg_spring.png");
            _townWall = artRegistry.GetSprite("ui/spring-festival-v4/court-props/ward-stone.png");
            _townCrate = artRegistry.GetSprite("ui/spring-festival-v4/court-props/gift-crate.png");
            BindCity(null, null);
            _bunSprite = artRegistry.GetSprite("runtime/battle-props-20261112/bun.png");
            _needleSprite = artRegistry.GetSprite("runtime/battle-props-20261112/needle.png");
            _pickupCapSprite = artRegistry.GetSprite("items/battlefield/masters/1-small-capacity.png");
            _pickupPowSprite = artRegistry.GetSprite("items/battlefield/masters/2-small-power.png");
            _pickupSpdSprite = artRegistry.GetSprite("items/battlefield/masters/3-speed-boot.png");
            _trappedBadgeSprite = artRegistry.GetSprite("ui/spring-festival-battle-status-v1/trapped.png");
        }

        private void BuildStaticBoard()
        {
            if (_boardBuilt) return;
            _boardBuilt = true;

            var rootGo = new GameObject("BattleArenaBoard");
            rootGo.transform.SetParent(transform, false);
            _boardRoot = rootGo.transform;

            UpdateCameraFraming(0f);

            // Layer 1: Softly desaturated sunlit Daoist courtyard surround (eliminates flat dark-green void)
            if (_courtyardBackdropSprite != null)
            {
                _courtyardBackdropRenderer = CreateRenderer("CourtyardOuterBackdrop", _boardRoot);
                _courtyardBackdropRenderer.sprite = _courtyardBackdropSprite;
                _courtyardBackdropRenderer.transform.position = new Vector3(GridW * 0.5f, GridH * 0.5f + 0.35f, 0f);
                Vector2 bsz = _courtyardBackdropSprite.bounds.size;
                float coverScale = Mathf.Max(31f / Mathf.Max(0.01f, bsz.x), 18f / Mathf.Max(0.01f, bsz.y));
                _courtyardBackdropRenderer.transform.localScale = new Vector3(coverScale, coverScale, 1f);
                _courtyardBackdropRenderer.color = new Color(0.68f, 0.72f, 0.70f, 1f);
                _courtyardBackdropRenderer.sortingOrder = -300;
            }

            // Layer 2: Hand-painted Spring Festival Daoist gourd stone arena floor (matches preview art 1:1!)
            if (_arenaMasterSprite != null)
            {
                _arenaMasterRenderer = CreateRenderer("ArenaMasterBoard", _boardRoot);
                _arenaMasterRenderer.sprite = _arenaMasterSprite;
                _arenaMasterRenderer.transform.position = new Vector3(GridW * 0.5f, GridH * 0.5f, 0f);
                Vector2 msz = _arenaMasterSprite.bounds.size;
                // Align hand-painted ornate crimson-gold & plum-blossom frame strictly with the unplayable 15x13 perimeter (x=0,14 / y=0,12)
                // so all 4 corner heroes (1.5,1.5)..(13.5,11.5) stand 100% cleanly on the inner stone courtyard tiles!
                _arenaMasterRenderer.transform.localScale = new Vector3(
                    (GridW + 1.05f) / Mathf.Max(0.01f, msz.x),
                    (GridH + 0.72f) / Mathf.Max(0.01f, msz.y),
                    1f);
                _arenaMasterRenderer.color = new Color(0.96f, 0.95f, 0.93f, 1f);
                _arenaMasterRenderer.sortingOrder = -200;
            }
            else
            {
                for (int y = 0; y < GridH; y++)
                {
                    for (int x = 0; x < GridW; x++)
                    {
                        Vector3 pos = GridToWorld(x + 0.5f, y + 0.5f);
                        var fl = CreateRenderer($"Floor_{x}_{y}", _boardRoot);
                        fl.sprite = _floorSprite;
                        fl.transform.position = pos;
                        FitSpriteToTile(fl, 1.02f);
                        fl.sortingOrder = -200;

                        bool isBorderWall = x == 0 || y == 0 || x == GridW - 1 || y == GridH - 1;
                        if (isBorderWall)
                        {
                            var wl = CreateRenderer($"Wall_{x}_{y}", _boardRoot);
                            wl.sprite = _wallSprite;
                            wl.transform.position = pos;
                            FitSpriteToTile(wl, 0.96f);
                            wl.sortingOrder = SortOrderForY(y + 0.5f, 0);
                        }
                    }
                }
            }
        }

        private void UpdateCameraFraming(float realDt)
        {
            if (arenaCamera == null) return;
            arenaCamera.orthographic = true;
            float aspect = Mathf.Max(0.6f, arenaCamera.aspect);
            // Frame 15x13 arena squarely in the open window below TopHudBar+CalloutBanner and between left/right touch HUD clusters!
            arenaCamera.orthographicSize = Mathf.Max(8.98f, (GridW * 0.62f) / aspect);

            Vector3 basePos = new Vector3(GridW * 0.5f, GridH * 0.5f + 1.05f, -10f);
            if (_trauma > 0f && !reduceCameraShake)
            {
                _trauma = Mathf.Max(0f, _trauma - realDt * 1.45f);
                float shake = _trauma * _trauma;
                _shakePhase += realDt * 34f;
                basePos.x += 0.28f * shake * Mathf.Sin(_shakePhase * 1.7f);
                basePos.y += 0.22f * shake * Mathf.Sin(_shakePhase * 2.3f);
            }
            arenaCamera.transform.position = basePos;
        }

        private SpriteRenderer CreateRenderer(string goName, Transform parent)
        {
            var go = new GameObject(goName);
            go.transform.SetParent(parent, false);
            var sr = go.AddComponent<SpriteRenderer>();
            if (_sharedSpriteMat != null) sr.sharedMaterial = _sharedSpriteMat;
            return sr;
        }

        private SpriteRenderer RentDynamic(bool useCrispForeground = true)
        {
            if (_poolCursor >= _dynamicPool.Count)
            {
                var sr = CreateRenderer($"Dyn_{_dynamicPool.Count}", _boardRoot);
                _dynamicPool.Add(sr);
            }
            var item = _dynamicPool[_poolCursor++];
            item.gameObject.SetActive(true);
            item.color = Color.white;
            if (useCrispForeground && _crispForegroundMat != null)
                item.sharedMaterial = _crispForegroundMat;
            else
                item.sharedMaterial = null;
            return item;
        }

        private void ReleaseUnusedDynamic()
        {
            for (int i = _poolCursor; i < _dynamicPool.Count; i++)
            {
                if (_dynamicPool[i].gameObject.activeSelf)
                    _dynamicPool[i].gameObject.SetActive(false);
            }
        }

        private static Vector3 GridToWorld(float gx, float gy) => new Vector3(gx, GridH - gy, 0f);
        private static int SortOrderForY(float gy, int layerBias) => Mathf.RoundToInt(gy * 20f) + layerBias;

        private static void FitSpriteToTile(SpriteRenderer sr, float targetTiles)
        {
            if (sr.sprite == null)
            {
                sr.transform.localScale = Vector3.one;
                return;
            }
            Vector2 sz = sr.sprite.bounds.size;
            float maxSide = Mathf.Max(0.01f, Mathf.Max(sz.x, sz.y));
            float s = targetTiles / maxSide;
            sr.transform.localScale = new Vector3(s, s, 1f);
        }

        public void RenderSnapshot(BattleSnapshotDto snap)
        {
            if (!_boardBuilt) BuildStaticBoard();
            SetArenaVisible(true);
            _latestSnap = snap;
            _hasSnap = true;
            ReconcileLocalPrediction(snap);
            ConsumeSnapshotEvents(snap);
            RenderFrame(0f);
        }

        private void ReconcileLocalPrediction(BattleSnapshotDto snap)
        {
            bool hasAuthWalls = snap.mode == "workshop_puzzle" || (snap.walls != null && snap.walls.Length > 0);
            for (int y = 0; y < GridH; y++)
            {
                for (int x = 0; x < GridW; x++)
                {
                    bool border = x == 0 || y == 0 || x == GridW - 1 || y == GridH - 1;
                    _predSolid[y, x] = border || (!hasAuthWalls && x % 2 == 0 && y % 2 == 0);
                    _predBubble[y, x] = false;
                }
            }
            if (snap.walls != null)
            {
                foreach (var w in snap.walls)
                    if (w.x >= 0 && w.x < GridW && w.y >= 0 && w.y < GridH)
                        _predSolid[w.y, w.x] = true;
            }
            if (snap.crates != null)
            {
                foreach (var c in snap.crates)
                    if (c.grid_x >= 0 && c.grid_x < GridW && c.grid_y >= 0 && c.grid_y < GridH)
                        _predSolid[c.grid_y, c.grid_x] = true;
            }
            if (snap.bubbles != null)
            {
                foreach (var b in snap.bubbles)
                    if (b.grid_x >= 0 && b.grid_x < GridW && b.grid_y >= 0 && b.grid_y < GridH)
                        _predBubble[b.grid_y, b.grid_x] = true;
            }

            if (!_predictionEnabled || string.IsNullOrEmpty(_localUserId) || snap.players == null)
            {
                _hasPred = false;
                return;
            }
            foreach (var p in snap.players)
            {
                if (p.user_id != _localUserId) continue;
                _predSpeed = p.speed > 0.1f ? p.speed : 4.2f;
                Vector2 serverPos = new Vector2(p.x, p.y);
                if (p.state != "alive" || !_hasPred || Vector2.Distance(_predPos, serverPos) > 1.8f)
                {
                    _predPos = serverPos;
                    _hasPred = p.state == "alive";
                    return;
                }
                // Soft reconciliation: allow expected forward lead along active move axis to prevent rubber-banding.
                Vector2 diff = serverPos - _predPos;
                if (!string.IsNullOrEmpty(_localMoveDir))
                {
                    GetDirDelta(_localMoveDir, out int dx, out int dy);
                    Vector2 fwd = new Vector2(dx, dy);
                    float along = Vector2.Dot(diff, fwd);
                    float maxLead = _predSpeed * 0.22f;
                    if (along < 0f && -along <= maxLead)
                        diff -= fwd * along;
                }
                _predPos += diff * 0.35f;
                return;
            }
            _hasPred = false;
        }

        private bool IsPredWalkable(int gx, int gy, int curGx, int curGy)
        {
            if (gx < 0 || gx >= GridW || gy < 0 || gy >= GridH) return false;
            if (_predSolid[gy, gx]) return false;
            if (_predBubble[gy, gx] && !(gx == curGx && gy == curGy)) return false;
            return true;
        }

        private void StepLocalPrediction(float dt)
        {
            if (!_predictionEnabled || !_hasPred || dt <= 0f) return;
            if (string.IsNullOrEmpty(_localMoveDir))
            {
                if (TryFindPlayerPos(_latestSnap, _localUserId, out Vector2 authPos))
                    _predPos = Vector2.Lerp(_predPos, authPos, 1f - Mathf.Exp(-14f * dt));
                return;
            }
            GetDirDelta(_localMoveDir, out int dx, out int dy);
            if (dx == 0 && dy == 0) return;

            float dist = _predSpeed * Mathf.Min(dt, 0.05f);
            float nx = _predPos.x + dx * dist;
            float ny = _predPos.y + dy * dist;
            int gx = Mathf.FloorToInt(_predPos.x);
            int gy = Mathf.FloorToInt(_predPos.y);
            int probeX = Mathf.FloorToInt(nx + dx * 0.34f);
            int probeY = Mathf.FloorToInt(ny + dy * 0.34f);
            bool aheadBlocked = !IsPredWalkable(probeX, probeY, gx, gy)
                || ((probeX != gx || probeY != gy) && !IsPredWalkable(gx + dx, gy + dy, gx, gy));

            if (dx != 0)
            {
                float cy = gy + 0.5f;
                if (!aheadBlocked)
                {
                    if (Mathf.Abs(cy - _predPos.y) <= 0.36f) ny = Mathf.MoveTowards(_predPos.y, cy, dist * 0.85f);
                }
                else
                {
                    float fracY = _predPos.y - gy;
                    if (fracY <= CornerSlideTol && IsPredWalkable(gx, gy - 1, gx, gy) && IsPredWalkable(gx + dx, gy - 1, gx, gy))
                    {
                        _predPos.y = Mathf.MoveTowards(_predPos.y, gy - 0.5f, dist * 0.95f);
                        return;
                    }
                    if ((1f - fracY) <= CornerSlideTol && IsPredWalkable(gx, gy + 1, gx, gy) && IsPredWalkable(gx + dx, gy + 1, gx, gy))
                    {
                        _predPos.y = Mathf.MoveTowards(_predPos.y, gy + 1.5f, dist * 0.95f);
                        return;
                    }
                }
            }
            else if (dy != 0)
            {
                float cx = gx + 0.5f;
                if (!aheadBlocked)
                {
                    if (Mathf.Abs(cx - _predPos.x) <= 0.36f) nx = Mathf.MoveTowards(_predPos.x, cx, dist * 0.85f);
                }
                else
                {
                    float fracX = _predPos.x - gx;
                    if (fracX <= CornerSlideTol && IsPredWalkable(gx - 1, gy, gx, gy) && IsPredWalkable(gx - 1, gy + dy, gx, gy))
                    {
                        _predPos.x = Mathf.MoveTowards(_predPos.x, gx - 0.5f, dist * 0.95f);
                        return;
                    }
                    if ((1f - fracX) <= CornerSlideTol && IsPredWalkable(gx + 1, gy, gx, gy) && IsPredWalkable(gx + 1, gy + dy, gx, gy))
                    {
                        _predPos.x = Mathf.MoveTowards(_predPos.x, gx + 1.5f, dist * 0.95f);
                        return;
                    }
                }
            }

            probeX = Mathf.FloorToInt(nx + dx * 0.34f);
            probeY = Mathf.FloorToInt(ny + dy * 0.34f);
            if (IsPredWalkable(probeX, probeY, gx, gy) && ((probeX == gx && probeY == gy) || IsPredWalkable(gx + dx, gy + dy, gx, gy)))
            {
                _predPos.x = nx;
                _predPos.y = ny;
            }
            else
            {
                if (dx > 0 && _predPos.x <= gx + 0.66f) _predPos.x = Mathf.Min(nx, gx + 0.66f);
                else if (dx < 0 && _predPos.x >= gx + 0.34f) _predPos.x = Mathf.Max(nx, gx + 0.34f);
                if (dy > 0 && _predPos.y <= gy + 0.66f) _predPos.y = Mathf.Min(ny, gy + 0.66f);
                else if (dy < 0 && _predPos.y >= gy + 0.34f) _predPos.y = Mathf.Max(ny, gy + 0.34f);
            }
        }

        private static void GetDirDelta(string dir, out int dx, out int dy)
        {
            dx = dy = 0;
            switch (dir)
            {
                case "N": dy = -1; break;
                case "S": dy = 1; break;
                case "W": dx = -1; break;
                case "E": dx = 1; break;
            }
        }

        private void Update()
        {
            if (!_arenaVisible || !_hasSnap) return;
            float dt = Time.deltaTime;
            _animTime += dt;
            UpdateCameraFraming(Time.unscaledDeltaTime);
            RenderFrame(dt);
        }

        private void ConsumeSnapshotEvents(BattleSnapshotDto snap)
        {
            if (snap.events == null) return;
            if (snap.tick < _lastEventTick)
            {
                _seenEvents.Clear();
                _lastEventTick = -1;
            }
            foreach (var ev in snap.events)
            {
                if (ev.tick < _lastEventTick) continue;
                string key = $"{ev.tick}|{ev.kind}|{ev.actor_id}|{ev.detail}";
                if (!_seenEvents.Add(key)) continue;
                _lastEventTick = Mathf.Max(_lastEventTick, ev.tick);

                switch (ev.kind)
                {
                    case "bubble_place":
                        if (!string.IsNullOrEmpty(ev.actor_id)) _playerPopTimer[ev.actor_id] = 0.18f;
                        if (TryParseGrid(ev.detail, out int px, out int py))
                            SpawnVfx(new Vector2(px + 0.5f, py + 0.5f), PlacePulseFrames, 0.28f, 1.15f, 3, Color.white);
                        break;
                    case "bubble_burst":
                        if (TryParseGrid(ev.detail, out int bx, out int by))
                        {
                            SpawnVfx(new Vector2(bx + 0.5f, by + 0.5f), BurstExplosionFrames, 0.36f, 1.85f, 14, Color.white);
                            AddTrauma(0.24f);
                        }
                        break;
                    case "player_trapped":
                    case "minion_trap":
                        if (TryFindPlayerPos(snap, ev.actor_id, out Vector2 tpos))
                        {
                            SpawnVfx(tpos, DamageFrames, 0.35f, 1.35f, 15, new Color(1f, 0.72f, 0.72f, 1f));
                            AddTrauma(0.32f);
                        }
                        break;
                    case "combo_cast":
                        foreach (string id in new[] { ev.actor_id, ev.detail })
                            if (TryFindPlayerPos(snap, id, out Vector2 pos))
                            {
                                _playerPopTimer[id] = 0.22f;
                                SpawnVfx(pos, BondArcUpperFrames, 0.55f, 2.25f, 16, Color.white);
                                SpawnVfx(pos, BondArcLowerFrames, 0.55f, 2.25f, 16, Color.white);
                            }
                        AddTrauma(0.30f);
                        break;
                    case "rescued":
                    case "needle_escape":
                    case "bond_rescue":
                        string rescueTarget = ev.kind == "needle_escape" ? ev.actor_id : ev.detail;
                        if (!string.IsNullOrEmpty(rescueTarget)) _playerPopTimer[rescueTarget] = 0.22f;
                        if (TryFindPlayerPos(snap, rescueTarget, out Vector2 rpos))
                        {
                            Color arcTint = ev.kind == "bond_rescue" ? new Color(1f, 0.85f, 0.30f, 1f) : Color.white;
                            SpawnVfx(rpos, RescuedFrames, 0.40f, 1.45f, 15, arcTint);
                            SpawnVfx(rpos + new Vector2(0f, -0.18f), BondArcUpperFrames, 0.45f, 1.55f, 16, arcTint);
                            SpawnVfx(rpos + new Vector2(0f, 0.18f), BondArcLowerFrames, 0.45f, 1.55f, 16, arcTint);
                            AddTrauma(0.22f);
                        }
                        break;
                    case "respawn":
                    case "coop_revive":
                        if (TryFindPlayerPos(snap, ev.actor_id, out Vector2 spPos))
                            SpawnVfx(spPos, RespawnFrames, 0.55f, 1.40f, 14, Color.white);
                        break;
                    case "pickup":
                        if (TryFindPlayerPos(snap, ev.actor_id, out Vector2 pkPos))
                        {
                            string cue = ev.detail == "power" ? "range" : (ev.detail == "speed" || ev.detail == "needle" || ev.detail == "capacity" ? ev.detail : "capacity");
                            SpawnVfx(pkPos, new[] { $"effects/spring-item-pickup-cues-v1/{cue}.png" }, 0.34f, 1.15f, 15, Color.white);
                        }
                        break;
                    case "boss_hit":
                    case "boss_trigger_stun":
                        if (snap.boss.active)
                        {
                            SpawnVfx(new Vector2(snap.boss.x, snap.boss.y), BurstExplosionFrames, 0.40f, 2.3f, 15, new Color(1f, 0.88f, 0.6f, 1f));
                            AddTrauma(0.45f);
                        }
                        break;
                    case "boss_defeat":
                        if (snap.boss.active)
                        {
                            SpawnVfx(new Vector2(snap.boss.x, snap.boss.y), BurstExplosionFrames, 0.55f, 2.8f, 16, Color.white);
                            AddTrauma(0.78f);
                        }
                        break;
                }
            }
            if (_seenEvents.Count > 128) _seenEvents.Clear();
        }

        private void SpawnVfx(Vector2 gridPos, string[] frames, float duration, float scale, int layerBias, Color tint)
        {
            if (_activeVfx.Count >= 48) _activeVfx.RemoveAt(0);
            _activeVfx.Add(new TimedVfx
            {
                gridPos = gridPos,
                elapsed = 0f,
                duration = duration,
                scale = scale,
                layerBias = layerBias,
                tint = tint,
                frames = frames
            });
        }

        private static bool TryParseGrid(string detail, out int gx, out int gy)
        {
            gx = gy = 0;
            if (string.IsNullOrEmpty(detail)) return false;
            var parts = detail.Split(',');
            return parts.Length == 2 && int.TryParse(parts[0], out gx) && int.TryParse(parts[1], out gy);
        }

        private static bool TryFindPlayerPos(BattleSnapshotDto snap, string userId, out Vector2 pos)
        {
            if (snap.players != null)
            {
                foreach (var p in snap.players)
                {
                    if (p.user_id == userId)
                    {
                        pos = new Vector2(p.x, p.y);
                        return true;
                    }
                }
            }
            pos = new Vector2(GridW * 0.5f, GridH * 0.5f);
            return false;
        }

        private Vector2 SmoothPos(Dictionary<string, Vector2> cache, string key, float targetX, float targetY, float dt)
        {
            Vector2 target = new Vector2(targetX, targetY);
            if (dt <= 0f || !cache.TryGetValue(key, out Vector2 cur) || Vector2.Distance(cur, target) > 2.2f)
            {
                cache[key] = target;
                return target;
            }
            Vector2 next = Vector2.Lerp(cur, target, 1f - Mathf.Exp(-18f * dt));
            cache[key] = next;
            return next;
        }

        private Vector2 SmoothPos(Dictionary<int, Vector2> cache, int key, float targetX, float targetY, float dt)
        {
            Vector2 target = new Vector2(targetX, targetY);
            if (dt <= 0f || !cache.TryGetValue(key, out Vector2 cur) || Vector2.Distance(cur, target) > 2.5f)
            {
                cache[key] = target;
                return target;
            }
            Vector2 next = Vector2.Lerp(cur, target, 1f - Mathf.Exp(-20f * dt));
            cache[key] = next;
            return next;
        }

        private void RenderFrame(float dt)
        {
            var snap = _latestSnap;
            _poolCursor = 0;

            if (arenaCamera != null)
            {
                if (competitiveClarityMode)
                    arenaCamera.backgroundColor = new Color(0.14f, 0.24f, 0.20f, 1f);
                else if (snap.workshop_tile_theme == "workshop_tile_wealth_temple")
                    arenaCamera.backgroundColor = new Color(0.28f, 0.20f, 0.11f, 1f);
                else if (!string.IsNullOrEmpty(snap.team_resonance_skin))
                    arenaCamera.backgroundColor = new Color(0.29f, 0.12f, 0.11f, 1f);
                else
                    arenaCamera.backgroundColor = new Color(0.14f, 0.24f, 0.20f, 1f);
            }

            if (_courtyardBackdropRenderer != null)
            {
                _courtyardBackdropRenderer.color = competitiveClarityMode
                    ? new Color(0.42f, 0.48f, 0.45f, 1f)
                    : (!string.IsNullOrEmpty(snap.team_resonance_skin)
                        ? new Color(0.76f, 0.72f, 0.68f, 1f)
                        : new Color(0.68f, 0.72f, 0.70f, 1f));
            }
            if (_arenaMasterRenderer != null)
            {
                _arenaMasterRenderer.color = competitiveClarityMode
                    ? new Color(0.84f, 0.85f, 0.84f, 1f)
                    : new Color(0.94f, 0.93f, 0.91f, 1f);
            }

            // Authoritative inner walls (supports custom workshop_puzzle layouts; falls back to classic pillars)
            if (snap.mode == "workshop_puzzle" || (snap.walls != null && snap.walls.Length > 0))
            {
                if (snap.walls != null)
                {
                    foreach (var w in snap.walls)
                    {
                        if (w.x <= 0 || w.y <= 0 || w.x >= GridW - 1 || w.y >= GridH - 1) continue;
                        DrawGroundShadow(w.x + 0.5f, w.y + 0.5f, 1.02f, 0.34f, 0.85f);
                        var sr = RentDynamic();
                        sr.sprite = _wallSprite;
                        sr.transform.position = GridToWorld(w.x + 0.5f, w.y + 0.5f);
                        FitSpriteToTile(sr, 1.04f);
                        sr.sortingOrder = SortOrderForY(w.y + 0.5f, 0);
                    }
                }
            }
            else
            {
                for (int y = 2; y < GridH - 1; y += 2)
                {
                    for (int x = 2; x < GridW - 1; x += 2)
                    {
                        DrawGroundShadow(x + 0.5f, y + 0.5f, 1.02f, 0.34f, 0.85f);
                        var sr = RentDynamic();
                        sr.sprite = _wallSprite;
                        sr.transform.position = GridToWorld(x + 0.5f, y + 0.5f);
                        FitSpriteToTile(sr, 1.04f);
                        sr.sortingOrder = SortOrderForY(y + 0.5f, 0);
                    }
                }
            }

            if (snap.buns != null && _bunSprite != null)
            {
                float bob = Mathf.Sin(_animTime * 4f) * 0.05f;
                foreach (var bun in snap.buns)
                {
                    if (!string.IsNullOrEmpty(bun.holder_id)) continue;
                    var sr = RentDynamic();
                    sr.sprite = _bunSprite;
                    sr.transform.position = GridToWorld(bun.grid_x + 0.5f, bun.grid_y + 0.5f) + new Vector3(0f, bob, 0f);
                    FitSpriteToTile(sr, 0.85f);
                    sr.sortingOrder = SortOrderForY(bun.grid_y + 0.5f, 3);
                }
            }

            if (snap.triggers != null)
            {
                foreach (var tr in snap.triggers)
                {
                    var sp = ResolveTriggerSprite(tr.element_id, tr.frame);
                    if (sp == null) continue;
                    var sr = RentDynamic();
                    sr.sprite = sp;
                    sr.transform.position = GridToWorld(tr.grid_x + 0.5f, tr.grid_y + 0.5f);
                    FitSpriteToTile(sr, 1.05f);
                    sr.sortingOrder = SortOrderForY(tr.grid_y + 0.5f, -5);
                }
            }

            if (snap.crates != null)
            {
                foreach (var c in snap.crates)
                {
                    DrawGroundShadow(c.grid_x + 0.5f, c.grid_y + 0.5f, 0.98f, 0.34f, 0.85f);
                    var sr = RentDynamic();
                    sr.sprite = _crateSprite;
                    sr.transform.position = GridToWorld(c.grid_x + 0.5f, c.grid_y + 0.5f);
                    FitSpriteToTile(sr, 0.98f);
                    sr.sortingOrder = SortOrderForY(c.grid_y + 0.5f, 0);
                }
            }

            if (snap.pickups != null)
            {
                float bob = Mathf.Sin(_animTime * 5f) * 0.06f;
                foreach (var pk in snap.pickups)
                {
                    DrawGroundShadow(pk.grid_x + 0.5f, pk.grid_y + 0.5f, 0.72f, 0.34f, 0.7f);
                    var sr = RentDynamic();
                    sr.sprite = ResolvePickupSprite(pk.kind);
                    sr.transform.position = GridToWorld(pk.grid_x + 0.5f, pk.grid_y + 0.5f) + new Vector3(0f, bob, 0f);
                    FitSpriteToTile(sr, 0.78f);
                    sr.sortingOrder = SortOrderForY(pk.grid_y + 0.5f, 2);
                }
            }

            if (snap.bubbles != null)
            {
                foreach (var b in snap.bubbles)
                {
                    Vector2 bp = SmoothPos(_interpBubbles, b.id, b.x, b.y, dt);
                    DrawGroundShadow(bp.x, bp.y, 0.84f, 0.32f, 0.85f);
                    int frame = Mathf.FloorToInt(_animTime * 6f + b.id) % 3;
                    var sr = RentDynamic();
                    sr.sprite = ResolveBubbleSprite(b.skin_id, frame);
                    float pulse = 1.04f + 0.08f * Mathf.Sin(_animTime * 8f + b.id);
                    sr.transform.position = GridToWorld(bp.x, bp.y);
                    FitSpriteToTile(sr, pulse);
                    sr.sortingOrder = SortOrderForY(bp.y, 4);

                    if (!string.IsNullOrEmpty(b.sliding_dir))
                    {
                        string kickKey = $"effects/spring-bubble-kick-trails-v1/kick-{b.sliding_dir.ToLowerInvariant()}.png";
                        var trailSp = artRegistry?.GetSprite(kickKey);
                        if (trailSp != null)
                        {
                            var trSr = RentDynamic();
                            trSr.sprite = trailSp;
                            trSr.transform.position = GridToWorld(bp.x, bp.y);
                            FitSpriteToTile(trSr, 1.15f);
                            trSr.sortingOrder = SortOrderForY(bp.y, 3);
                        }
                    }
                }
            }

            if (snap.flames != null)
            {
                int flameFrame = Mathf.FloorToInt(_animTime * 18f) % 9;
                var flameSp = artRegistry?.GetSprite($"effects/flames/flame10/0{flameFrame}.png")
                              ?? artRegistry?.GetSprite("effects/flames/flame10/00.png");
                foreach (var f in snap.flames)
                {
                    var sr = RentDynamic();
                    sr.sprite = flameSp;
                    sr.transform.position = GridToWorld(f.grid_x + 0.5f, f.grid_y + 0.5f);
                    FitSpriteToTile(sr, 1.08f);
                    sr.sortingOrder = SortOrderForY(f.grid_y + 0.5f, 12);
                }
            }

            if (snap.minions != null)
            {
                int walkFrame = Mathf.FloorToInt(_animTime * 10f) % 24;
                var secondarySp = artRegistry?.GetSprite($"native-final-d48dead2/dew-jade-slime-secondary/frames/walk/frame-{walkFrame:00}.png");
                foreach (var m in snap.minions)
                {
                    Vector2 mp = SmoothPos(_interpMinions, m.id, m.x, m.y, dt);
                    Vector3 pos = GridToWorld(mp.x, mp.y);
                    var baseSr = RentDynamic();
                    baseSr.sprite = _slimeBaseSprite;
                    baseSr.transform.position = pos;
                    FitSpriteToTile(baseSr, 1.05f);
                    baseSr.sortingOrder = SortOrderForY(mp.y, 6);

                    if (m.has_secondary_coat && secondarySp != null)
                    {
                        var secSr = RentDynamic();
                        secSr.sprite = secondarySp;
                        secSr.transform.position = pos;
                        FitSpriteToTile(secSr, 1.05f);
                        secSr.sortingOrder = SortOrderForY(mp.y, 7);
                    }
                }
            }

            if (snap.boss.active)
            {
                Vector2 targetBoss = new Vector2(snap.boss.x, snap.boss.y);
                if (dt <= 0f || !_hasBossInterp || Vector2.Distance(_interpBoss, targetBoss) > 2.5f)
                    _interpBoss = targetBoss;
                else
                    _interpBoss = Vector2.Lerp(_interpBoss, targetBoss, 1f - Mathf.Exp(-14f * dt));
                _hasBossInterp = true;

                var bossSr = RentDynamic();
                bossSr.sprite = ResolveBossSprite(snap.boss.phase);
                bossSr.transform.position = GridToWorld(_interpBoss.x, _interpBoss.y);
                FitSpriteToTile(bossSr, snap.boss.enraged ? 2.35f : 2.2f);
                if (snap.boss.enraged) bossSr.color = new Color(1f, 0.82f, 0.82f, 1f);
                bossSr.sortingOrder = SortOrderForY(_interpBoss.y, 9);

                // Boss skill telegraph reticle
                if (snap.boss.telegraph_sec > 0f && snap.boss.skill_target_x > 0)
                {
                    var warnSr = RentDynamic();
                    warnSr.sprite = artRegistry?.GetSprite("effects/spring-sky-bubble-landing-v1/01-cue.png")
                                    ?? artRegistry?.GetSprite("effects/spring-festival-v1/burst.png");
                    warnSr.transform.position = GridToWorld(snap.boss.skill_target_x + 0.5f, snap.boss.skill_target_y + 0.5f);
                    float pulse = 1.05f + 0.2f * Mathf.Abs(Mathf.Sin(_animTime * 14f));
                    FitSpriteToTile(warnSr, pulse);
                    warnSr.color = new Color(1f, 0.35f, 0.25f, 0.85f);
                    warnSr.sortingOrder = SortOrderForY(snap.boss.skill_target_y + 0.5f, 11);
                }
            }

            StepLocalPrediction(dt);

            if (snap.players != null)
            {
                foreach (var p in snap.players)
                {
                    Vector2 pp = (_predictionEnabled && _hasPred && p.user_id == _localUserId && p.state == "alive")
                        ? _predPos
                        : SmoothPos(_interpPlayers, p.user_id, p.x, p.y, dt);
                    if (p.state != "dead")
                        DrawGroundShadow(pp.x, pp.y, 1.06f, 0.36f, 1.0f);
                    var sr = RentDynamic();
                    sr.sprite = ResolveHeroSprite(p);
                    // Calibrate hero height against crates/pillars (256x256 portrait sprites have ~28% transparent margin)
                    sr.transform.position = GridToWorld(pp.x, pp.y - 0.16f);
                    FitSpriteToTile(sr, 1.62f);
                    if (_playerPopTimer.TryGetValue(p.user_id, out float popLeft) && popLeft > 0f)
                    {
                        float nextPop = popLeft - dt;
                        _playerPopTimer[p.user_id] = nextPop;
                        float wave = Mathf.Sin(Mathf.Clamp01(1f - popLeft / 0.22f) * Mathf.PI);
                        Vector3 sc = sr.transform.localScale;
                        sr.transform.localScale = new Vector3(sc.x * (1f + 0.22f * wave), sc.y * (1f - 0.14f * wave), 1f);
                    }
                    sr.sortingOrder = SortOrderForY(pp.y, 8);
                    if (p.state == "dead") sr.color = new Color(1f, 1f, 1f, 0.45f);
                    else if (!competitiveClarityMode && p.dye_id == "dye_vermilion_gold") sr.color = new Color(1f, 0.92f, 0.78f, 1f);
                    else if (!competitiveClarityMode && p.dye_id == "dye_celadon_frost") sr.color = new Color(0.84f, 0.96f, 1f, 1f);
                    else if (p.is_bot) sr.color = new Color(0.95f, 0.92f, 1f, 1f);

                    // 0-P2W pure visual cosmetics (mount glow on speed pickup + trailing companion), hidden in clarity mode
                    if (!competitiveClarityMode && p.state == "alive")
                    {
                        if (p.mount_visual_active && !string.IsNullOrEmpty(p.mount_skin_id))
                        {
                            var mountSp = artRegistry?.GetSprite(p.mount_skin_id == "mount_jade_spring_basin"
                                ? "ui/spring-mode-badges-v1/push.png"
                                : "ui/spring-mode-badges-v1/soccer.png");
                            if (mountSp != null)
                            {
                                var msr = RentDynamic();
                                msr.sprite = mountSp;
                                msr.transform.position = GridToWorld(pp.x, pp.y + 0.34f);
                                FitSpriteToTile(msr, 0.75f);
                                msr.color = new Color(1f, 0.95f, 0.75f, 0.85f);
                                msr.sortingOrder = SortOrderForY(pp.y, 6);
                            }
                        }
                        if (!string.IsNullOrEmpty(p.companion_id))
                        {
                            var compSp = artRegistry?.GetSprite(p.companion_id == "companion_cloud_alpaca"
                                ? "ui/spring-mode-badges-v1/bun.png"
                                : "ui/spring-mode-badges-v1/adventure.png");
                            if (compSp != null)
                            {
                                var csr = RentDynamic();
                                csr.sprite = compSp;
                                float bob = Mathf.Sin(_animTime * 5f + pp.x) * 0.06f;
                                csr.transform.position = GridToWorld(pp.x - 0.48f, pp.y + 0.12f) + new Vector3(0f, bob, 0f);
                                FitSpriteToTile(csr, p.companion_stage >= 2 ? 0.56f : 0.44f);
                                csr.sortingOrder = SortOrderForY(pp.y, 7);
                            }
                        }
                    }

                    if (snap.mode == "classic_pvp" && snap.players.Length == 4 && p.state != "dead")
                    {
                        // One mark for jade, two for vermilion, gold for the local hero.
                        for (int mark = 0; mark < p.team_id && mark < 2; mark++)
                        {
                            var pip = RentDynamic();
                            pip.sprite = _pickupCapSprite;
                            pip.transform.position = GridToWorld(pp.x + (p.team_id == 1 ? 0 : mark * 0.34f - 0.17f), pp.y + 0.38f);
                            FitSpriteToTile(pip, 0.54f);
                            pip.color = p.user_id == _localUserId ? Color.yellow : p.team_id == 1 ? Color.cyan : new Color(1f, 0.3f, 0.2f);
                            pip.sortingOrder = SortOrderForY(pp.y, 10);
                        }
                        if (p.shield_ticks > 0)
                        {
                            var aura = RentDynamic();
                            aura.sprite = artRegistry.GetSprite(BondArcUpperFrames[0]);
                            aura.transform.position = GridToWorld(pp.x, pp.y);
                            FitSpriteToTile(aura, 1.85f + 0.1f * Mathf.Sin(Time.time * 8f));
                            aura.sortingOrder = SortOrderForY(pp.y, 11);
                        }
                    }

                    // Colour-blind-safe pulsing trapped cue above trapped heroes so teammates spot rescues instantly
                    if (p.state == "trapped" && _trappedBadgeSprite != null)
                    {
                        var cueSr = RentDynamic();
                        cueSr.sprite = _trappedBadgeSprite;
                        cueSr.transform.position = GridToWorld(pp.x, pp.y - 0.68f);
                        FitSpriteToTile(cueSr, 0.72f + 0.14f * Mathf.Abs(Mathf.Sin(_animTime * 11f)));
                        cueSr.color = new Color(1f, 0.90f, 0.35f, 0.95f);
                        cueSr.sortingOrder = SortOrderForY(pp.y, 16);
                    }
                }
            }

            // Step and render active one-shot VFX pool
            for (int i = _activeVfx.Count - 1; i >= 0; i--)
            {
                var v = _activeVfx[i];
                v.elapsed += dt;
                if (v.elapsed >= v.duration)
                {
                    _activeVfx.RemoveAt(i);
                    continue;
                }
                _activeVfx[i] = v;
                if (v.frames == null || v.frames.Length == 0 || artRegistry == null) continue;
                int fIdx = Mathf.Clamp(Mathf.FloorToInt((v.elapsed / v.duration) * v.frames.Length), 0, v.frames.Length - 1);
                var sp = artRegistry.GetSprite(v.frames[fIdx]);
                if (sp == null) continue;
                var vsr = RentDynamic();
                vsr.sprite = sp;
                vsr.transform.position = GridToWorld(v.gridPos.x, v.gridPos.y);
                FitSpriteToTile(vsr, v.scale);
                Color c = v.tint;
                c.a *= Mathf.Clamp01(1f - (v.elapsed / v.duration) * 0.4f) * (competitiveClarityMode ? 0.55f : 1f);
                vsr.color = c;
                vsr.sortingOrder = SortOrderForY(v.gridPos.y, v.layerBias);
            }

            ReleaseUnusedDynamic();
        }

        public Sprite ResolveHeroSprite(BattlePlayerDto p)
        {
            if (artRegistry == null) return null;
            string slug = HeroSlug(p.hero_id);
            string d = string.IsNullOrEmpty(p.facing) ? "s" : p.facing.ToLowerInvariant();
            if (d != "n" && d != "s" && d != "e" && d != "w") d = "s";

            if (p.state == "dead")
                return artRegistry.GetSprite($"characters/classics-{slug}-eliminated-v1/eliminated-{d}.png")
                    ?? artRegistry.GetSprite($"characters/classics-independent-battle-v1/{slug}/{d}.png");

            if (p.state == "trapped")
            {
                string[] frames = { "01-enclose.png", "02-sealed.png", "03-lean-left.png", "04-lean-right.png" };
                int idx = Mathf.FloorToInt(_animTime * 6f) % frames.Length;
                return artRegistry.GetSprite($"characters/classics-{slug}-bubble-capture-v1/{frames[idx]}")
                    ?? artRegistry.GetSprite($"characters/classics-independent-battle-v1/{slug}/{d}.png");
            }

            if (p.carrying_bun)
                return artRegistry.GetSprite($"characters/classics-{slug}-carry-bun-v1/carry-{d}.png")
                    ?? artRegistry.GetSprite($"characters/classics-independent-battle-v1/{slug}/{d}.png");

            bool walkPhase = Mathf.FloorToInt(_animTime * 7f) % 2 == 1;
            if (walkPhase)
            {
                var run = artRegistry.GetSprite($"characters/classics-independent-run-v1/{slug}/{d}.png");
                if (run != null) return run;
            }
            return artRegistry.GetSprite($"characters/classics-independent-battle-v1/{slug}/{d}.png");
        }

        public Sprite ResolveBubbleSprite(string skinId, int frameIdx)
        {
            if (artRegistry == null) return null;
            int f = Mathf.Clamp(frameIdx, 0, 2);
            if (!competitiveClarityMode && (skinId == "1189" || skinId == "1445"))
            {
                var skinned = artRegistry.GetSprite($"effects/bubbles/skins/{skinId}/0{f}.png");
                if (skinned != null) return skinned;
            }
            string[] defFrames = { "00.png", "01.png", "03.png" };
            return artRegistry.GetSprite($"effects/bubbles/bomb-1/{defFrames[f]}")
                ?? artRegistry.GetSprite("effects/bubbles/bomb-1/00.png");
        }

        public Sprite ResolveTriggerSprite(int elementId, int frame)
        {
            if (artRegistry == null) return null;
            switch (elementId)
            {
                case 17021: return artRegistry.GetSprite($"native-final-d48dead2/map-trigger-17021/trigger-{frame % 4:00}.png");
                case 5021: return artRegistry.GetSprite($"native-final-d48dead2/map-trigger-variants/5021/trigger-{frame % 4:00}.png");
                case 5034: return artRegistry.GetSprite($"native-final-d48dead2/map-trigger-variants/5034/trigger-{frame % 3:00}.png");
                case 19032: return artRegistry.GetSprite($"native-final-d48dead2/map-trigger-variants/19032/trigger-{frame % 3:00}.png");
                default: return null;
            }
        }

        private Sprite ResolvePickupSprite(string kind)
        {
            switch (kind)
            {
                case "capacity": return _pickupCapSprite;
                case "power": return _pickupPowSprite;
                case "speed": return _pickupSpdSprite;
                case "needle": return _needleSprite;
                default: return _bunSprite;
            }
        }

        private Sprite ResolveBossSprite(string phase)
        {
            if (artRegistry == null) return _bossActiveSprite;
            int f = (Mathf.FloorToInt(_animTime * 6f) % 4) + 1;
            switch (phase)
            {
                case "arrival": return artRegistry.GetSprite($"creatures/spring-festival-boss-arrival-v1/arrival-0{f}.png") ?? _bossActiveSprite;
                case "bump": return artRegistry.GetSprite($"creatures/spring-festival-boss-bump-v1/bump-0{f}.png") ?? _bossActiveSprite;
                case "defeat": return artRegistry.GetSprite($"creatures/spring-festival-boss-defeat-v1/defeat-0{f}.png") ?? _bossActiveSprite;
                default: return _bossActiveSprite;
            }
        }

        private static string HeroSlug(string heroId)
        {
            switch (heroId)
            {
                case "lin_chong": return "lin-chong";
                case "sun_wukong": return "sun-wukong";
                case "zhao_yun": return "zhao-yun";
                default: return "guan-yu";
            }
        }
    }
}
