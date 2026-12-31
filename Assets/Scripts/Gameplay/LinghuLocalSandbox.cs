using System;
using System.Collections.Generic;
using Linghu.Network;
using UnityEngine;

namespace Linghu.Gameplay
{
    /// <summary>
    /// Zero-server offline practice arena matching authoritative server physics, 0-P2W rules,
    /// and human-like fast-brain PVE AI:
    /// - 180-deg symmetric crates, bilateral corner-sliding, 0.15s input buffering, weighted drops (MaxNeedles=3)
    /// - Human-like bot brain (blast-time field, bounded chain depth, BFS no-suicide placement, persona weights,
    ///   delayed needle & teammate-wait thrift, goal hysteresis, emotes & callouts)
    /// - Solo coop_expedition partner AI + chaser/flanker slimes + telegraphed/enraged Boss & trigger stuns.
    /// </summary>
    public sealed class LinghuLocalSandbox
    {
        private const int W = 15;
        private const int H = 13;
        private const int MaxNeedles = 3;
        private const float CornerSlideTol = 0.44f;
        private const float InputBufferSec = 0.15f;

        private struct FlameOwner
        {
            public int x;
            public int y;
            public float ttl;
            public string ownerId;
        }

        private struct MinionAi
        {
            public float dirX;
            public float dirY;
            public float thinkCd;
            public float hurtCd;
        }

        private static readonly string[] BotNames = { "青松道友", "云游竹客", "玄元锦鲤", "踏雪听风", "玉衡散人", "灯下问茶" };
        private static readonly int[,] CardDirs = { { 0, -1 }, { 0, 1 }, { 1, 0 }, { -1, 0 } };
        private static readonly string[] CardDirNames = { "N", "S", "E", "W" };

        private readonly int[,] _grid = new int[H, W]; // 0=empty, 1=wall, 2=crate
        private readonly List<BattleCrateDto> _crates = new List<BattleCrateDto>(64);
        private readonly List<BattleBubbleDto> _bubbles = new List<BattleBubbleDto>(16);
        private readonly List<FlameOwner> _flames = new List<FlameOwner>(64);
        private readonly List<BattleFlameDto> _flameDtos = new List<BattleFlameDto>(64);
        private readonly List<BattlePickupDto> _pickups = new List<BattlePickupDto>(24);
        private readonly List<BattleTriggerDto> _triggers = new List<BattleTriggerDto>(4);
        private readonly List<BattleMinionDto> _minions = new List<BattleMinionDto>(8);
        private readonly List<MinionAi> _minionAi = new List<MinionAi>(8);
        private readonly List<BattleEventDto> _events = new List<BattleEventDto>(24);

        // Pre-allocated AI scratch buffers (zero per-tick heap churn).
        private readonly float[,] _blastField = new float[H, W];
        private readonly int[,] _bfsDist = new int[H, W];
        private readonly string[,] _bfsFirstDir = new string[H, W];
        private readonly int[] _bfsQx = new int[W * H];
        private readonly int[] _bfsQy = new int[W * H];

        private BattlePlayerDto _player;
        private BattlePlayerDto _bot;
        private BattleBossDto _boss;
        private string _moveDir = "";
        private string _botDir = "";
        private string _botDifficulty = "normal";
        private string _botPersona = "trickster";
        private float _botAggression = 0.68f;
        private float _botFarmBias = 0.58f;
        private float _botTrapBias = 0.85f;
        private float _botRescueBias = 0.75f;
        private float _botThink;
        private float _botNeedleDelay;
        private float _botEmoteCd;
        private float _botCalloutCd;
        private float _botPauseSec;
        private bool _botGreeted;
        private string _botIntent = "";
        private int _botTargetX = -1;
        private int _botTargetY = -1;
        private float _botCommitUntil;
        private float _perceiveCd;
        private float _perceivedHumanX;
        private float _perceivedHumanY;
        private string _perceivedHumanFacing = "S";

        private float _bossHurtCooldown;
        private float _bossAttackCd = 2.6f;
        private float _bossStunImmunity;
        private float _bossPostSkillPause;
        private float _bossPatrolDir = 1f;
        private int _bossSkillIdx;
        private float _bossPhaseSec;

        private float _elapsedSec;
        private float _remainingSec = 180f;
        private int _tick;
        private int _nextId = 1;
        private uint _rng = 0x9E3779B9u;
        private string _phase = "running";
        private int _winnerTeam;
        private string _mode = "classic_pvp";
        private string _resonance = "";
        private string _bufferedCmd = "";
        private float _bufferTtl;

        public string MapId { get; set; } = "spring_town_01";
        public bool IsActive { get; private set; }
        public string LastSfxEvent { get; private set; } = "";

        public void Start(string heroId, string bubbleSkinId, string mode, string resonanceSkin)
        {
            Start(heroId, bubbleSkinId, mode, resonanceSkin, "normal");
        }

        public void Start(string heroId, string bubbleSkinId, string mode, string resonanceSkin, string botDifficulty)
        {
            _mode = string.IsNullOrEmpty(mode) ? "classic_pvp" : mode;
            _resonance = resonanceSkin ?? "";
            _botDifficulty = NormalizeDifficulty(botDifficulty);
            _phase = "running";
            _winnerTeam = 0;
            _elapsedSec = 0f;
            _remainingSec = _mode == "coop_expedition" ? 240f : 180f;
            _tick = 0;
            _rng = (uint)(Environment.TickCount ^ (_mode.GetHashCode() * 16777619) ^ 0x51A7F3C1);
            if (_rng == 0) _rng = 0x9E3779B9u;

            _moveDir = "";
            _botDir = "";
            _bufferedCmd = "";
            _bufferTtl = 0f;
            _bossHurtCooldown = 0f;
            _bossAttackCd = 2.6f;
            _bossStunImmunity = 0f;
            _bossPostSkillPause = 0f;
            _bossPatrolDir = 1f;
            _bossSkillIdx = 0;
            _bossPhaseSec = 0f;
            _bubbles.Clear();
            _flames.Clear();
            _pickups.Clear();
            _triggers.Clear();
            _minions.Clear();
            _minionAi.Clear();
            _events.Clear();

            for (int y = 0; y < H; y++)
            {
                for (int x = 0; x < W; x++)
                {
                    if (x == 0 || y == 0 || x == W - 1 || y == H - 1 || (x % 2 == 0 && y % 2 == 0))
                        _grid[y, x] = 1;
                    else
                        _grid[y, x] = 0;
                }
            }

            // Symmetric 4-quadrant / 180-deg crates matching server engine.
            for (int y = 1; y <= H / 2; y++)
            {
                for (int x = 1; x < W - 1; x++)
                {
                    if (y == H / 2 && x > W / 2) continue;
                    int mx = W - 1 - x;
                    int my = H - 1 - y;
                    if (_grid[y, x] != 0 || _grid[my, mx] != 0) continue;
                    if (IsSpawnSafe(x, y) || IsSpawnSafe(mx, my)) continue;
                    if (_mode == "coop_expedition" && (y == H / 2 || x == W / 2 || my == H / 2 || mx == W / 2)) continue;
                    int fx = Mathf.Min(x, mx);
                    int fy = Mathf.Min(y, my);
                    if ((fx + fy) % 3 == 0 || (fx * 3 + fy * 5) % 7 == 0)
                    {
                        _grid[y, x] = 2;
                        _grid[my, mx] = 2;
                    }
                }
            }

            // Place all 4 d48dead2 interactive trigger elements.
            _triggers.Add(new BattleTriggerDto { element_id = 17021, grid_x = 7, grid_y = 3, frame = 0, kind = "stone_gate" });
            _triggers.Add(new BattleTriggerDto { element_id = 5021, grid_x = 3, grid_y = 6, frame = 0, kind = "coral_pillar" });
            _triggers.Add(new BattleTriggerDto { element_id = 5034, grid_x = 11, grid_y = 6, frame = 0, kind = "festival_sailboat" });
            _triggers.Add(new BattleTriggerDto { element_id = 19032, grid_x = 7, grid_y = 9, frame = 0, kind = "jade_tent" });
            foreach (var tr in _triggers) _grid[tr.grid_y, tr.grid_x] = 0;

            _player = new BattlePlayerDto
            {
                user_id = "local_player",
                nickname = "本地道友",
                hero_id = string.IsNullOrEmpty(heroId) ? "guan_yu" : heroId,
                bubble_skin_id = bubbleSkinId ?? "",
                team_id = 1,
                is_bot = false,
                connected = true,
                x = 1.5f,
                y = 1.5f,
                facing = "S",
                state = "alive",
                speed = 4.2f,
                max_bubbles = 2,
                power = 2,
                needles = 1
            };
            _perceivedHumanX = _player.x;
            _perceivedHumanY = _player.y;
            _perceivedHumanFacing = _player.facing;
            _perceiveCd = 0f;

            string[] botHeroPool = { "zhao_yun", "lin_chong", "sun_wukong", "guan_yu" };
            string[] botSkinPool = { "", "1189", "1445" };
            bool isCoop = _mode == "coop_expedition";
            _bot = new BattlePlayerDto
            {
                user_id = isCoop ? "bot_partner_1" : "bot_1",
                nickname = BotNames[(int)(NextRand() % (uint)BotNames.Length)],
                hero_id = botHeroPool[(int)(NextRand() % (uint)botHeroPool.Length)],
                bubble_skin_id = botSkinPool[(int)(NextRand() % (uint)botSkinPool.Length)],
                team_id = isCoop ? 1 : 2,
                is_bot = true,
                connected = true,
                x = W - 1.5f,
                y = H - 1.5f,
                facing = "N",
                state = "alive",
                speed = 4.2f,
                max_bubbles = 2,
                power = 2,
                needles = 1
            };
            InitBotPersona(isCoop ? "partner" : "");

            if (isCoop)
            {
                _grid[5, 7] = 0;
                _grid[7, 7] = 0;
                _minions.Add(new BattleMinionDto { id = _nextId++, kind = "dew_jade_slime", role = "chaser", has_secondary_coat = true, x = 7.5f, y = 4.5f, hp = 2 });
                _minionAi.Add(new MinionAi { dirX = 1f, dirY = 0f, thinkCd = 0.25f });
                _minions.Add(new BattleMinionDto { id = _nextId++, kind = "dew_jade_slime", role = "flanker", has_secondary_coat = true, x = 7.5f, y = 8.5f, hp = 2 });
                _minionAi.Add(new MinionAi { dirX = -1f, dirY = 0f, thinkCd = 0.35f });
                _boss = new BattleBossDto
                {
                    active = true,
                    id = "dragon_lantern_beast",
                    name = "盘龙铜灯兽",
                    phase = "active",
                    x = 7.5f,
                    y = 6.5f,
                    hp = 6,
                    max_hp = 6,
                    tactic = "balanced"
                };
                PushEvent("boss_arrival", "boss", "盘龙铜灯兽登场");
            }
            else
            {
                _boss = default;
            }

            IsActive = true;
        }

        private static string NormalizeDifficulty(string d)
        {
            if (d == "casual" || d == "normal" || d == "master") return d;
            return "normal";
        }

        private uint NextRand()
        {
            uint x = _rng;
            x ^= x << 13;
            x ^= x >> 17;
            x ^= x << 5;
            _rng = x == 0 ? 0x9E3779B9u : x;
            return _rng;
        }

        private float Rand01() => (NextRand() & 0xFFFFu) / 65536f;

        private void InitBotPersona(string forced)
        {
            if (string.IsNullOrEmpty(forced))
            {
                string[] pool = { "rusher", "farmer", "trickster" };
                _botPersona = pool[(int)(NextRand() % (uint)pool.Length)];
            }
            else
            {
                _botPersona = forced;
            }
            _botThink = 0.55f + Rand01() * 0.30f;
            _botNeedleDelay = 0f;
            _botEmoteCd = 1.4f + Rand01() * 1.4f;
            _botCalloutCd = 0f;
            _botPauseSec = 0f;
            _botGreeted = false;
            _botIntent = "";
            _botTargetX = -1;
            _botTargetY = -1;
            _botCommitUntil = 0f;
            switch (_botPersona)
            {
                case "rusher": _botAggression = 0.85f; _botFarmBias = 0.42f; _botTrapBias = 0.72f; _botRescueBias = 0.65f; break;
                case "farmer": _botAggression = 0.45f; _botFarmBias = 0.90f; _botTrapBias = 0.82f; _botRescueBias = 0.75f; break;
                case "partner": _botAggression = 0.62f; _botFarmBias = 0.55f; _botTrapBias = 0.78f; _botRescueBias = 1.00f; break;
                default: _botAggression = 0.68f; _botFarmBias = 0.58f; _botTrapBias = 0.92f; _botRescueBias = 0.72f; break;
            }
        }

        private static bool IsSpawnSafe(int x, int y)
        {
            return (Mathf.Abs(x - 1) + Mathf.Abs(y - 1) <= 2)
                || (Mathf.Abs(x - (W - 2)) + Mathf.Abs(y - (H - 2)) <= 2)
                || (Mathf.Abs(x - (W - 2)) + Mathf.Abs(y - 1) <= 2)
                || (Mathf.Abs(x - 1) + Mathf.Abs(y - (H - 2)) <= 2);
        }

        private void PushEvent(string kind, string actorId, string detail)
        {
            _events.Add(new BattleEventDto { tick = _tick, kind = kind, actor_id = actorId, detail = detail });
            if (_events.Count > 24) _events.RemoveAt(0);
        }

        public void Stop() => IsActive = false;
        public void SetMove(string dir) => _moveDir = dir ?? "";

        public void PlaceBubble()
        {
            if (!TryPlaceBubble(ref _player, false))
            {
                _bufferedCmd = "place_bubble";
                _bufferTtl = InputBufferSec;
            }
        }

        public void UseNeedle()
        {
            if (!TryUseNeedle(ref _player))
            {
                if (_player.needles > 0)
                {
                    _bufferedCmd = "use_needle";
                    _bufferTtl = InputBufferSec;
                }
            }
        }

        public void KickBubble() => TryKickBubble(ref _player);
        public void PushBox() => TryPushBox(ref _player);
        public void TriggerSwitch() => TryActivateNearestTrigger(_player.user_id, _player.x, _player.y);

        private bool TryPlaceBubble(ref BattlePlayerDto actor, bool isBot)
        {
            if (!IsActive || _phase != "running" || actor.state != "alive") return false;
            int gx = Mathf.FloorToInt(actor.x);
            int gy = Mathf.FloorToInt(actor.y);
            if (!InBounds(gx, gy) || _grid[gy, gx] != 0) return false;
            int owned = 0;
            for (int i = 0; i < _bubbles.Count; i++)
            {
                if (_bubbles[i].grid_x == gx && _bubbles[i].grid_y == gy) return false;
                if (_bubbles[i].owner_id == actor.user_id) owned++;
            }
            if (owned >= actor.max_bubbles) return false;
            _bubbles.Add(new BattleBubbleDto
            {
                id = _nextId++,
                owner_id = actor.user_id,
                skin_id = actor.bubble_skin_id,
                grid_x = gx,
                grid_y = gy,
                x = gx + 0.5f,
                y = gy + 0.5f,
                power = actor.power,
                fuse_sec = 2.4f,
                sliding_dir = ""
            });
            if (!isBot) LastSfxEvent = "bubble-place";
            PushEvent("bubble_place", actor.user_id, $"{gx},{gy}");
            return true;
        }

        private bool TryUseNeedle(ref BattlePlayerDto actor)
        {
            if (!IsActive || actor.state != "trapped" || actor.needles <= 0) return false;
            actor.needles--;
            actor.state = "alive";
            actor.trapped_sec = 0f;
            if (!actor.is_bot) LastSfxEvent = "needle";
            PushEvent("needle_escape", actor.user_id, "铜针自救脱困");
            return true;
        }

        private bool TryKickBubble(ref BattlePlayerDto actor)
        {
            if (!IsActive || _phase != "running" || actor.state != "alive") return false;
            DirDelta(actor.facing, out int dx, out int dy);
            if (dx == 0 && dy == 0) return false;
            int tx = Mathf.FloorToInt(actor.x) + dx;
            int ty = Mathf.FloorToInt(actor.y) + dy;
            for (int i = 0; i < _bubbles.Count; i++)
            {
                var b = _bubbles[i];
                if (b.grid_x == tx && b.grid_y == ty && string.IsNullOrEmpty(b.sliding_dir))
                {
                    b.sliding_dir = actor.facing;
                    _bubbles[i] = b;
                    LastSfxEvent = "bubble-kick";
                    PushEvent("bubble_kick", actor.user_id, actor.facing);
                    return true;
                }
            }
            return false;
        }

        private bool TryPushBox(ref BattlePlayerDto actor)
        {
            if (!IsActive || _phase != "running" || actor.state != "alive") return false;
            DirDelta(actor.facing, out int dx, out int dy);
            if (dx == 0 && dy == 0) return false;
            int tx = Mathf.FloorToInt(actor.x) + dx;
            int ty = Mathf.FloorToInt(actor.y) + dy;
            int nx = tx + dx;
            int ny = ty + dy;
            if (!InBounds(tx, ty) || !InBounds(nx, ny)) return false;
            if (_grid[ty, tx] != 2 || _grid[ny, nx] != 0 || HasBubbleAt(nx, ny)) return false;
            _grid[ty, tx] = 0;
            _grid[ny, nx] = 2;
            LastSfxEvent = "wood-push";
            PushEvent("box_push", actor.user_id, $"{tx},{ty}->{nx},{ny}");
            return true;
        }

        private bool TryActivateNearestTrigger(string actorId, float x, float y)
        {
            int gx = Mathf.FloorToInt(x);
            int gy = Mathf.FloorToInt(y);
            for (int i = 0; i < _triggers.Count; i++)
            {
                var tr = _triggers[i];
                if (Mathf.Abs(tr.grid_x - gx) + Mathf.Abs(tr.grid_y - gy) <= 2)
                {
                    tr.active = true;
                    tr.frame = (tr.frame + 1) % 4;
                    _triggers[i] = tr;
                    PushEvent("map_trigger", actorId, $"{tr.element_id}:{tr.frame}");
                    OnTriggerActivatedForBoss(actorId, tr.element_id);
                    return true;
                }
            }
            return false;
        }

        public BattleSnapshotDto Step(float dt)
        {
            LastSfxEvent = "";
            if (_phase == "running" && dt > 0f)
            {
                _tick++;
                _elapsedSec += dt;
                _remainingSec = Mathf.Max(0f, _remainingSec - dt);
                if (_bossHurtCooldown > 0f) _bossHurtCooldown -= dt;
                if (_bossStunImmunity > 0f) _bossStunImmunity -= dt;

                StepHumanlikeBot(dt);
                StepActor(ref _player, _moveDir, dt);
                StepActor(ref _bot, _botDir, dt);
                StepBubbles(dt);
                StepFlames(dt);
                StepPickupsAndRescue();
                if (_mode == "coop_expedition")
                {
                    StepCoopMinionsAndBoss(dt);
                }
                StepInputBuffer(dt);
                CheckWin();
            }

            _crates.Clear();
            for (int y = 1; y < H - 1; y++)
                for (int x = 1; x < W - 1; x++)
                    if (_grid[y, x] == 2)
                        _crates.Add(new BattleCrateDto { grid_x = x, grid_y = y, pushable = _mode == "box_push" });

            _flameDtos.Clear();
            for (int i = 0; i < _flames.Count; i++)
                _flameDtos.Add(new BattleFlameDto { grid_x = _flames[i].x, grid_y = _flames[i].y, ttl_sec = _flames[i].ttl });

            return new BattleSnapshotDto
            {
                type = _phase == "finished" ? "match_over" : "snapshot",
                tick = _tick,
                room_id = "offline_sandbox",
                mode = _mode,
                map_id = MapId,
                affix = "standard",
                team_resonance_skin = _resonance,
                bot_difficulty = _botDifficulty,
                grid_width = W,
                grid_height = H,
                phase = _phase,
                winner_team = _winnerTeam,
                remaining_sec = _remainingSec,
                wave = _mode == "coop_expedition" ? 3 : 1,
                players = new[] { _player, _bot },
                bubbles = _bubbles.ToArray(),
                flames = _flameDtos.ToArray(),
                pickups = _pickups.ToArray(),
                crates = _crates.ToArray(),
                triggers = _triggers.ToArray(),
                boss = _boss,
                minions = _minions.ToArray(),
                events = _events.ToArray()
            };
        }

        // --- Human-like fast-brain AI (mirrors server-battle/internal/sim/ai_humanlike.go) ---

        private void GetDifficultyParams(out int chainDepth, out float perceiveSec, out float reactMin, out float reactSpan, out float dangerCap, out float suboptChance, out float needleMin, out float needleSpan)
        {
            if (_botDifficulty == "casual")
            {
                chainDepth = 1; perceiveSec = 0.30f; reactMin = 0.25f; reactSpan = 0.22f; dangerCap = 0.20f; suboptChance = 0.26f; needleMin = 0.70f; needleSpan = 0.85f;
            }
            else if (_botDifficulty == "master")
            {
                chainDepth = -1; perceiveSec = 0.12f; reactMin = 0.11f; reactSpan = 0.11f; dangerCap = 0.09f; suboptChance = 0.04f; needleMin = 0.38f; needleSpan = 0.48f;
            }
            else
            {
                chainDepth = 2; perceiveSec = 0.20f; reactMin = 0.17f; reactSpan = 0.19f; dangerCap = 0.14f; suboptChance = 0.14f; needleMin = 0.50f; needleSpan = 0.75f;
            }
        }

        private void StepHumanlikeBot(float dt)
        {
            if (_bot.state == "dead") { _botDir = ""; return; }
            GetDifficultyParams(out int chainDepth, out float perceiveSec, out float reactMin, out float reactSpan, out float dangerCap, out float suboptChance, out float needleMin, out float needleSpan);

            _perceiveCd -= dt;
            if (_perceiveCd <= 0f)
            {
                _perceiveCd = perceiveSec;
                _perceivedHumanX = _player.x;
                _perceivedHumanY = _player.y;
                _perceivedHumanFacing = _player.facing;
            }

            if (_botEmoteCd > 0f) _botEmoteCd -= dt;
            if (!_botGreeted && _elapsedSec >= 1.4f && _bot.state == "alive")
            {
                _botGreeted = true;
                if (Rand01() < 0.70f) EmitBotEmote("spring_greet");
                if (_mode == "coop_expedition") EmitBotCallout("道友并肩上，我来帮你盯机关和救援！");
            }

            if (_bot.state == "trapped")
            {
                _botDir = "";
                if (_botNeedleDelay <= 0f)
                {
                    _botNeedleDelay = needleMin + Rand01() * needleSpan;
                    if (Rand01() < 0.45f) EmitBotEmote("sweat");
                }
                _botNeedleDelay -= dt;
                if (_bot.needles <= 0 || _botNeedleDelay > 0f) return;
                // Wait for nearby teammate rescue instead of wasting needle.
                if (_player.team_id == _bot.team_id && _player.state == "alive" &&
                    Vector2.Distance(new Vector2(_player.x, _player.y), new Vector2(_bot.x, _bot.y)) <= 4.0f &&
                    _bot.trapped_sec > 1.35f)
                {
                    return;
                }
                TryUseNeedle(ref _bot);
                _botNeedleDelay = 0f;
                return;
            }
            _botNeedleDelay = 0f;

            ComputeBlastField(-1, -1, 0, 0f, chainDepth);
            int gx = Mathf.FloorToInt(_bot.x);
            int gy = Mathf.FloorToInt(_bot.y);
            bool inDangerNow = InBounds(gx, gy) && _blastField[gy, gx] <= 1.75f;

            if (_botPauseSec > 0f && !inDangerNow)
            {
                _botPauseSec -= dt;
                _botDir = "";
                return;
            }
            _botThink -= dt;
            if (_botThink > 0f && !inDangerNow) return;
            if (inDangerNow && _botThink > dangerCap)
            {
                _botThink = dangerCap;
                return;
            }
            _botThink = inDangerNow ? (Mathf.Max(0.08f, dangerCap * 0.85f) + Rand01() * 0.08f) : (reactMin + Rand01() * reactSpan);

            RunBfs(gx, gy, _bot.speed, 0.25f);

            // 1. Escape imminent danger.
            if (InBounds(gx, gy) && _blastField[gy, gx] <= 1.65f)
            {
                string esc = ChooseBestEscapeDir(gx, gy);
                if (!string.IsNullOrEmpty(esc))
                {
                    _botDir = esc;
                    _botIntent = "escape";
                    if (_blastField[gy, gx] <= 0.60f && Rand01() < 0.18f) EmitBotEmote("sweat");
                }
                return;
            }

            // 2. Opportunistic kick toward opponent or boss.
            if (TryBotKick(gx, gy)) return;

            // 3. Utility goal scoring with commitment hysteresis.
            string bestIntent = ""; int bestTx = -1, bestTy = -1; string bestDir = ""; float bestScore = -1e9f;
            string secIntent = ""; int secTx = -1, secTy = -1; string secDir = ""; float secScore = -1e9f;

            void Consider(string intent, int tx, int ty, float baseScore)
            {
                if (!InBounds(tx, ty)) return;
                int dist = _bfsDist[ty, tx];
                if (dist < 0) return;
                if (_botIntent == intent && _botTargetX == tx && _botTargetY == ty && _elapsedSec < _botCommitUntil)
                    baseScore *= 1.30f;
                float sc = baseScore - dist * 2.4f;
                if (sc > bestScore)
                {
                    secIntent = bestIntent; secTx = bestTx; secTy = bestTy; secDir = bestDir; secScore = bestScore;
                    bestIntent = intent; bestTx = tx; bestTy = ty; bestDir = _bfsFirstDir[ty, tx]; bestScore = sc;
                }
                else if (sc > secScore)
                {
                    secIntent = intent; secTx = tx; secTy = ty; secDir = _bfsFirstDir[ty, tx]; secScore = sc;
                }
            }

            // 3a. Rescue human partner or pop trapped opponent.
            if (_player.state == "trapped")
            {
                int px = Mathf.FloorToInt(_player.x);
                int py = Mathf.FloorToInt(_player.y);
                if (InBounds(px, py) && _bfsDist[py, px] >= 0)
                {
                    float eta = _bfsDist[py, px] / Mathf.Max(1f, _bot.speed);
                    if (eta < _player.trapped_sec - 0.25f)
                    {
                        if (_player.team_id == _bot.team_id) Consider("rescue", px, py, 135f * (0.65f + 0.55f * _botRescueBias));
                        else Consider("pop_enemy", px, py, 95f * (0.7f + 0.5f * _botAggression));
                    }
                }
            }

            // 3b. Pickups (partner yields drops right next to human).
            for (int i = 0; i < _pickups.Count; i++)
            {
                var pk = _pickups[i];
                if (_botPersona == "partner" && _player.state == "alive")
                {
                    float dh = Vector2.Distance(new Vector2(_player.x, _player.y), new Vector2(pk.grid_x + 0.5f, pk.grid_y + 0.5f));
                    float db = Vector2.Distance(new Vector2(_bot.x, _bot.y), new Vector2(pk.grid_x + 0.5f, pk.grid_y + 0.5f));
                    if (dh <= 2.6f && dh <= db + 0.8f && _player.pickups <= _bot.pickups) continue;
                }
                float need = pk.kind == "speed" ? 74f : (pk.kind == "capacity" ? 70f : (pk.kind == "power" ? 66f : 56f));
                Consider("pickup", pk.grid_x, pk.grid_y, need * (0.65f + 0.60f * _botFarmBias));
            }

            // 3c. Crate farming (strong early game, cools down as stats grow).
            float maturity = (_bot.max_bubbles - 2) * 0.18f + (_bot.power - 2) * 0.15f;
            float farmDrive = Mathf.Max(0.25f, 1f - maturity) * _botFarmBias * (_elapsedSec < 22f ? 1.18f : 1f);
            int bcx = -1, bcy = -1; float bcScore = -1e9f;
            for (int y = 1; y < H - 1; y++)
            {
                for (int x = 1; x < W - 1; x++)
                {
                    if (_bfsDist[y, x] < 0 || !float.IsPositiveInfinity(_blastField[y, x])) continue;
                    int adj = CountAdjacentCrates(x, y);
                    if (adj == 0) continue;
                    float sc = adj * 16f - _bfsDist[y, x] * 2.8f;
                    if (sc > bcScore) { bcScore = sc; bcx = x; bcy = y; }
                }
            }
            if (bcx >= 0) Consider("farm_crate", bcx, bcy, (52f + bcScore * 0.5f) * farmDrive);

            // 3d. Combat harassment / coop PVE objectives.
            if (_mode != "coop_expedition")
            {
                if (_player.state == "alive")
                {
                    DirDelta(_perceivedHumanFacing, out int ldx, out int ldy);
                    int fx = Mathf.FloorToInt(_perceivedHumanX);
                    int fy = Mathf.FloorToInt(_perceivedHumanY);
                    int lx = InBounds(fx + ldx, fy + ldy) && _grid[fy + ldy, fx + ldx] == 0 ? fx + ldx : fx;
                    int ly = InBounds(fx + ldx, fy + ldy) && _grid[fy + ldy, fx + ldx] == 0 ? fy + ldy : fy;
                    if (NearestReachableTo(lx, ly, out int ax, out int ay))
                    {
                        float pressure = 58f + 36f * _botAggression + 18f * maturity + (_remainingSec <= 35f ? 22f : 0f);
                        Consider("harass", ax, ay, pressure);
                    }
                }
            }
            else
            {
                for (int i = 0; i < _minions.Count; i++)
                {
                    var m = _minions[i];
                    if (NearestReachableTo(Mathf.FloorToInt(m.x), Mathf.FloorToInt(m.y), out int ax, out int ay))
                        Consider("hunt_minion", ax, ay, 74f);
                }
                if (_boss.active && _boss.phase == "active")
                {
                    int lx = Mathf.FloorToInt(_boss.x + _bossPatrolDir * 1.5f);
                    int ly = Mathf.FloorToInt(_boss.y);
                    if (NearestReachableTo(lx, ly, out int ax, out int ay))
                        Consider("hunt_boss", ax, ay, 82f);
                    if (_bossStunImmunity <= 0f)
                    {
                        for (int i = 0; i < _triggers.Count; i++)
                        {
                            var tr = _triggers[i];
                            Consider("hit_trigger", tr.grid_x, tr.grid_y, (_boss.telegraph_sec > 0f || _boss.enraged) ? 98f : 76f);
                        }
                    }
                }
            }

            if (string.IsNullOrEmpty(bestIntent)) { _botDir = ""; return; }
            if (!string.IsNullOrEmpty(secIntent) && bestScore - secScore < 10f && Rand01() < suboptChance)
            {
                bestIntent = secIntent; bestTx = secTx; bestTy = secTy; bestDir = secDir;
            }
            if (_botIntent != bestIntent || _botTargetX != bestTx || _botTargetY != bestTy)
            {
                _botIntent = bestIntent; _botTargetX = bestTx; _botTargetY = bestTy;
                _botCommitUntil = _elapsedSec + 1.8f + Rand01() * 1.6f;
            }

            // 4. Safe bubble placement (strict BFS escape pre-check prevents self-trapping).
            if (_elapsedSec >= 0.70f && ShouldBotPlaceBubble(gx, gy, bestIntent) && CanBotEscapeIfPlace(gx, gy))
            {
                if (TryPlaceBubble(ref _bot, true))
                {
                    ComputeBlastField(-1, -1, 0, 0f, chainDepth);
                    RunBfs(gx, gy, _bot.speed, 0.22f);
                    string esc = ChooseBestEscapeDir(gx, gy);
                    if (!string.IsNullOrEmpty(esc))
                    {
                        _botDir = esc;
                        _botIntent = "escape";
                        return;
                    }
                }
            }

            if (bestIntent == "hit_trigger" && Mathf.Abs(bestTx - gx) + Mathf.Abs(bestTy - gy) <= 2)
            {
                TryActivateNearestTrigger(_bot.user_id, _bot.x, _bot.y);
                return;
            }
            if (!string.IsNullOrEmpty(bestDir))
            {
                if (bestIntent == "harass" && _botPersona == "trickster" && Rand01() < 0.08f)
                {
                    _botPauseSec = 0.14f + Rand01() * 0.10f;
                    _botDir = "";
                    return;
                }
                _botDir = bestDir;
            }
            else
            {
                _botDir = "";
            }
        }

        private bool ShouldBotPlaceBubble(int gx, int gy, string intent)
        {
            if (intent == "rescue") return false;
            if (intent == "farm_crate" && CountAdjacentCrates(gx, gy) > 0) return true;
            if (_mode != "coop_expedition")
            {
                if (_player.state != "alive") return false;
                int fx = Mathf.FloorToInt(_perceivedHumanX);
                int fy = Mathf.FloorToInt(_perceivedHumanY);
                int dist = Mathf.Abs(fx - gx) + Mathf.Abs(fy - gy);
                if (dist <= 2) return true;
                if ((fx == gx && Mathf.Abs(fy - gy) <= _bot.power + 1) || (fy == gy && Mathf.Abs(fx - gx) <= _bot.power + 1))
                {
                    if (HasClearRay(gx, gy, fx, fy) && Rand01() < 0.45f + 0.45f * _botTrapBias) return true;
                }
            }
            else
            {
                for (int i = 0; i < _minions.Count; i++)
                {
                    int mx = Mathf.FloorToInt(_minions[i].x);
                    int my = Mathf.FloorToInt(_minions[i].y);
                    if (Mathf.Abs(mx - gx) + Mathf.Abs(my - gy) <= 2 ||
                        ((mx == gx || my == gy) && Mathf.Abs(mx - gx) + Mathf.Abs(my - gy) <= _bot.power))
                        return true;
                }
                if (_boss.active && (_boss.phase == "active" || _boss.phase == "bump"))
                {
                    int bx = Mathf.FloorToInt(_boss.x);
                    int by = Mathf.FloorToInt(_boss.y);
                    if ((Mathf.Abs(bx - gx) <= _bot.power + 1 && Mathf.Abs(by - gy) <= 1) ||
                        (Mathf.Abs(by - gy) <= _bot.power + 1 && Mathf.Abs(bx - gx) <= 1))
                        return true;
                }
            }
            return false;
        }

        private bool CanBotEscapeIfPlace(int gx, int gy)
        {
            if (!InBounds(gx, gy) || _grid[gy, gx] != 0 || HasBubbleAt(gx, gy)) return false;
            int owned = 0;
            for (int i = 0; i < _bubbles.Count; i++) if (_bubbles[i].owner_id == _bot.user_id) owned++;
            if (owned >= _bot.max_bubbles) return false;
            ComputeBlastField(gx, gy, _bot.power, 2.4f, -1);
            RunBfs(gx, gy, _bot.speed, 0.30f);
            for (int y = 1; y < H - 1; y++)
            {
                for (int x = 1; x < W - 1; x++)
                {
                    if ((x != gx || y != gy) && _bfsDist[y, x] > 0 && float.IsPositiveInfinity(_blastField[y, x]))
                    {
                        if (_bfsDist[y, x] / Mathf.Max(1f, _bot.speed) + 0.42f < _blastField[gy, gx])
                            return true;
                    }
                }
            }
            return false;
        }

        private bool TryBotKick(int gx, int gy)
        {
            for (int d = 0; d < 4; d++)
            {
                int dx = CardDirs[d, 0], dy = CardDirs[d, 1];
                int bx = gx + dx, by = gy + dy;
                int bIdx = FindBubbleIndex(bx, by);
                if (bIdx < 0 || !string.IsNullOrEmpty(_bubbles[bIdx].sliding_dir) || _bubbles[bIdx].fuse_sec > 1.85f) continue;
                bool hostile = false;
                for (int step = 1; step <= 6; step++)
                {
                    int tx = bx + dx * step, ty = by + dy * step;
                    if (!InBounds(tx, ty) || _grid[ty, tx] != 0) break;
                    if (_mode != "coop_expedition" && _player.state != "dead" && Mathf.FloorToInt(_player.x) == tx && Mathf.FloorToInt(_player.y) == ty)
                    {
                        hostile = true; break;
                    }
                    if (_boss.active && Mathf.Abs(Mathf.FloorToInt(_boss.x) - tx) <= 1 && Mathf.Abs(Mathf.FloorToInt(_boss.y) - ty) <= 1)
                    {
                        hostile = true; break;
                    }
                }
                if (hostile && Rand01() < 0.35f + 0.45f * _botAggression)
                {
                    _bot.facing = CardDirNames[d];
                    if (TryKickBubble(ref _bot))
                    {
                        if (Rand01() < 0.25f) EmitBotEmote("smirk");
                        return true;
                    }
                }
            }
            return false;
        }

        private void ComputeBlastField(int extraX, int extraY, int extraPower, float extraFuse, int maxChainHops)
        {
            for (int y = 0; y < H; y++)
                for (int x = 0; x < W; x++)
                    _blastField[y, x] = float.PositiveInfinity;

            for (int i = 0; i < _flames.Count; i++)
                if (InBounds(_flames[i].x, _flames[i].y))
                    _blastField[_flames[i].y, _flames[i].x] = 0f;

            int count = _bubbles.Count + (extraX >= 0 ? 1 : 0);
            if (count == 0) return;

            int[] bx = new int[count];
            int[] by = new int[count];
            int[] bp = new int[count];
            float[] bf = new float[count];
            for (int i = 0; i < _bubbles.Count; i++)
            {
                bx[i] = _bubbles[i].grid_x;
                by[i] = _bubbles[i].grid_y;
                bp[i] = _bubbles[i].power;
                bf[i] = Mathf.Max(0.05f, _bubbles[i].fuse_sec);
            }
            if (extraX >= 0)
            {
                bx[count - 1] = extraX; by[count - 1] = extraY; bp[count - 1] = extraPower; bf[count - 1] = extraFuse;
            }

            int iters = maxChainHops < 0 ? count : Mathf.Min(count, maxChainHops);
            float[] prev = new float[count];
            for (int iter = 0; iter < iters; iter++)
            {
                bool changed = false;
                Array.Copy(bf, prev, count);
                for (int i = 0; i < count; i++)
                {
                    for (int d = 0; d < 4; d++)
                    {
                        for (int s = 1; s <= bp[i]; s++)
                        {
                            int tx = bx[i] + CardDirs[d, 0] * s;
                            int ty = by[i] + CardDirs[d, 1] * s;
                            if (!InBounds(tx, ty) || _grid[ty, tx] == 1) break;
                            for (int j = 0; j < count; j++)
                            {
                                if (i != j && bx[j] == tx && by[j] == ty && prev[i] < bf[j])
                                {
                                    bf[j] = prev[i];
                                    changed = true;
                                }
                            }
                            if (_grid[ty, tx] == 2) break;
                        }
                    }
                }
                if (!changed) break;
            }

            for (int i = 0; i < count; i++)
            {
                if (InBounds(bx[i], by[i]) && bf[i] < _blastField[by[i], bx[i]])
                    _blastField[by[i], bx[i]] = bf[i];
                for (int d = 0; d < 4; d++)
                {
                    for (int s = 1; s <= bp[i]; s++)
                    {
                        int tx = bx[i] + CardDirs[d, 0] * s;
                        int ty = by[i] + CardDirs[d, 1] * s;
                        if (!InBounds(tx, ty) || _grid[ty, tx] == 1) break;
                        if (bf[i] < _blastField[ty, tx]) _blastField[ty, tx] = bf[i];
                        if (_grid[ty, tx] == 2) break;
                    }
                }
            }
        }

        private void RunBfs(int sx, int sy, float speed, float margin)
        {
            for (int y = 0; y < H; y++)
                for (int x = 0; x < W; x++)
                {
                    _bfsDist[y, x] = -1;
                    _bfsFirstDir[y, x] = "";
                }
            if (!InBounds(sx, sy)) return;
            int head = 0, tail = 0;
            _bfsDist[sy, sx] = 0;
            _bfsQx[tail] = sx; _bfsQy[tail] = sy; tail++;
            float spd = Mathf.Max(1f, speed);

            while (head < tail)
            {
                int cx = _bfsQx[head], cy = _bfsQy[head]; head++;
                int cd = _bfsDist[cy, cx];
                for (int d = 0; d < 4; d++)
                {
                    int nx = cx + CardDirs[d, 0];
                    int ny = cy + CardDirs[d, 1];
                    if (!InBounds(nx, ny) || _bfsDist[ny, nx] >= 0) continue;
                    if (_grid[ny, nx] != 0 || HasBubbleAt(nx, ny)) continue;
                    if (_blastField[ny, nx] <= (cd + 1) / spd + margin) continue;
                    if (_mode == "coop_expedition" && HasHostileNear(nx, ny)) continue;
                    _bfsDist[ny, nx] = cd + 1;
                    _bfsFirstDir[ny, nx] = cd == 0 ? CardDirNames[d] : _bfsFirstDir[cy, cx];
                    _bfsQx[tail] = nx; _bfsQy[tail] = ny; tail++;
                }
            }
        }

        private string ChooseBestEscapeDir(int gx, int gy)
        {
            string bestDir = "";
            float bestSc = -1e9f;
            for (int y = 1; y < H - 1; y++)
            {
                for (int x = 1; x < W - 1; x++)
                {
                    int d = _bfsDist[y, x];
                    if (d <= 0) continue;
                    float sc = -d * 3f + (float.IsPositiveInfinity(_blastField[y, x]) ? 100f : _blastField[y, x] * 12f);
                    if (sc > bestSc) { bestSc = sc; bestDir = _bfsFirstDir[y, x]; }
                }
            }
            if (!string.IsNullOrEmpty(bestDir)) return bestDir;
            for (int d = 0; d < 4; d++)
            {
                int nx = gx + CardDirs[d, 0], ny = gy + CardDirs[d, 1];
                if (InBounds(nx, ny) && _grid[ny, nx] == 0 && !HasBubbleAt(nx, ny) && _blastField[ny, nx] > _blastField[gy, gx])
                    return CardDirNames[d];
            }
            return "";
        }

        private bool NearestReachableTo(int tx, int ty, out int rx, out int ry)
        {
            rx = -1; ry = -1;
            float best = 1e9f;
            for (int y = 1; y < H - 1; y++)
            {
                for (int x = 1; x < W - 1; x++)
                {
                    if (_bfsDist[y, x] < 0) continue;
                    int dt = Mathf.Abs(x - tx) + Mathf.Abs(y - ty);
                    if (dt > 4) continue;
                    float sc = dt * 3f + _bfsDist[y, x] * 0.4f;
                    if (sc < best) { best = sc; rx = x; ry = y; }
                }
            }
            return rx >= 0;
        }

        private void EmitBotEmote(string emoteId)
        {
            if (_botEmoteCd > 0f || string.IsNullOrEmpty(emoteId)) return;
            _bot.last_emote = emoteId;
            _botEmoteCd = 7f + Rand01() * 5f;
            PushEvent("emote", _bot.user_id, emoteId);
        }

        private void EmitBotCallout(string text)
        {
            if (string.IsNullOrEmpty(text) || _elapsedSec < _botCalloutCd) return;
            _botCalloutCd = _elapsedSec + 8f;
            PushEvent("ai_callout", _bot.user_id, text);
        }

        // --- Coop minions & Boss tactics ---

        private void StepCoopMinionsAndBoss(float dt)
        {
            ComputeBlastField(-1, -1, 0, 0f, -1);
            for (int i = 0; i < _minions.Count; i++)
            {
                var m = _minions[i];
                var ai = _minionAi[i];
                if (ai.hurtCd > 0f) ai.hurtCd -= dt;
                ai.thinkCd -= dt;
                if (ai.thinkCd <= 0f)
                {
                    ai.thinkCd = 0.25f + Rand01() * 0.20f;
                    ChooseMinionDir(m, ref ai);
                }
                float spd = m.role == "flanker" ? 2.15f : 1.95f;
                float nx = m.x + ai.dirX * spd * dt;
                float ny = m.y + ai.dirY * spd * dt;
                if (ai.dirX != 0f) ny = Mathf.MoveTowards(m.y, Mathf.Floor(m.y) + 0.5f, spd * 0.65f * dt);
                else if (ai.dirY != 0f) nx = Mathf.MoveTowards(m.x, Mathf.Floor(m.x) + 0.5f, spd * 0.65f * dt);
                int gx = Mathf.FloorToInt(nx), gy = Mathf.FloorToInt(ny);
                bool blocked = !InBounds(gx, gy) || _grid[gy, gx] != 0 || HasBubbleAt(gx, gy);
                bool danger = InBounds(gx, gy) && _blastField[gy, gx] <= 0.75f;
                if (blocked || (danger && Rand01() < 0.80f)) ChooseMinionDir(m, ref ai);
                else { m.x = nx; m.y = ny; }

                if (_player.state == "alive" && Vector2.Distance(new Vector2(_player.x, _player.y), new Vector2(m.x, m.y)) <= 0.65f)
                {
                    _player.state = "trapped"; _player.trapped_sec = 4.0f; LastSfxEvent = "trapped";
                    PushEvent("minion_trap", m.kind, _player.user_id);
                }
                if (_bot.state == "alive" && Vector2.Distance(new Vector2(_bot.x, _bot.y), new Vector2(m.x, m.y)) <= 0.65f)
                {
                    _bot.state = "trapped"; _bot.trapped_sec = 4.0f;
                    PushEvent("minion_trap", m.kind, _bot.user_id);
                }
                _minions[i] = m;
                _minionAi[i] = ai;
            }

            if (!_boss.active) return;
            if (_boss.phase == "bump")
            {
                _bossPhaseSec -= dt;
                if (_bossPhaseSec <= 0f) _boss.phase = "active";
                return;
            }
            if (_boss.phase != "active") return;

            if (!_boss.enraged && _boss.max_hp > 0 && _boss.hp * 2 <= _boss.max_hp)
            {
                _boss.enraged = true;
                PushEvent("boss_enrage", "boss", $"{_boss.name}进入二阶段狂暴");
            }
            if (_boss.telegraph_sec > 0f)
            {
                _boss.telegraph_sec = Mathf.Max(0f, _boss.telegraph_sec - dt);
                if (_boss.telegraph_sec <= 0f) ExecuteBossSkill();
                return;
            }
            if (_bossPostSkillPause > 0f) { _bossPostSkillPause -= dt; return; }

            float bspd = _boss.enraged ? 2.65f : 2.0f;
            int bx = Mathf.FloorToInt(_boss.x), by = Mathf.FloorToInt(_boss.y);
            if (InBounds(bx, by) && _blastField[by, bx] <= 1.25f)
            {
                float bestSafe = _blastField[by, bx], tx = _boss.x, ty = _boss.y;
                for (int d = 0; d < 4; d++)
                {
                    int nx = bx + CardDirs[d, 0], ny = by + CardDirs[d, 1];
                    if (nx < 2 || nx > W - 3 || ny < 2 || ny > H - 3 || _grid[ny, nx] == 1) continue;
                    if (_blastField[ny, nx] > bestSafe) { bestSafe = _blastField[ny, nx]; tx = nx + 0.5f; ty = ny + 0.5f; }
                }
                _boss.x = Mathf.MoveTowards(_boss.x, tx, bspd * dt);
                _boss.y = Mathf.MoveTowards(_boss.y, ty, bspd * dt);
            }
            else
            {
                float nx = _boss.x + _bossPatrolDir * bspd * dt;
                if (nx < 2.5f || nx > W - 2.5f) _bossPatrolDir = -_bossPatrolDir;
                else _boss.x = nx;
                if (_boss.enraged && _player.state == "alive")
                    _boss.y = Mathf.MoveTowards(_boss.y, Mathf.Clamp(_player.y, 2.5f, H - 2.5f), bspd * 0.45f * dt);
            }

            _bossAttackCd -= dt;
            if (_bossAttackCd <= 0f)
            {
                _bossSkillIdx++;
                DirDelta(_player.facing, out int pdx, out int pdy);
                int tx = Mathf.Clamp(Mathf.FloorToInt(_player.x) + pdx, 1, W - 2);
                int ty = Mathf.Clamp(Mathf.FloorToInt(_player.y) + pdy, 1, H - 2);
                _boss.skill_target_x = tx;
                _boss.skill_target_y = ty;
                _boss.pending_skill = (_bossSkillIdx % 2 == 0) ? "lantern_cross" : "lantern_lead_bombs";
                _boss.telegraph_sec = _boss.enraged ? 0.65f : 0.85f;
                PushEvent("boss_telegraph", "boss", $"{_boss.pending_skill}@{tx},{ty}");
            }
        }

        private void ExecuteBossSkill()
        {
            string skill = _boss.pending_skill;
            _boss.pending_skill = "";
            _bossAttackCd = _boss.enraged ? 2.6f : 3.4f;
            _bossPostSkillPause = _boss.enraged ? 0.25f : 0.40f;
            int bx = Mathf.FloorToInt(_boss.x), by = Mathf.FloorToInt(_boss.y);
            if (skill == "lantern_cross")
            {
                int[,] offs = { { 2, 0 }, { -2, 0 }, { 0, 2 }, { 0, -2 } };
                for (int i = 0; i < 4; i++) SpawnBossBubble(bx + offs[i, 0], by + offs[i, 1], 2, 2.3f);
            }
            else
            {
                SpawnBossBubble(_boss.skill_target_x, _boss.skill_target_y, 2, 2.2f);
                SpawnBossBubble(bx, by, 2, 2.2f);
            }
            PushEvent("boss_skill", "boss", skill);
        }

        private void SpawnBossBubble(int gx, int gy, int power, float fuse)
        {
            if (!InBounds(gx, gy) || _grid[gy, gx] != 0 || HasBubbleAt(gx, gy)) return;
            _bubbles.Add(new BattleBubbleDto
            {
                id = _nextId++, owner_id = "boss", skin_id = "1445",
                grid_x = gx, grid_y = gy, x = gx + 0.5f, y = gy + 0.5f, power = power, fuse_sec = fuse, sliding_dir = ""
            });
        }

        private void OnTriggerActivatedForBoss(string actorId, int elementId)
        {
            if (_mode != "coop_expedition" || !_boss.active || _boss.phase != "active" || _bossStunImmunity > 0f) return;
            _boss.telegraph_sec = 0f;
            _boss.pending_skill = "";
            _boss.phase = "bump";
            _bossPhaseSec = 0.95f;
            _bossStunImmunity = 6.0f;
            LastSfxEvent = "damage";
            PushEvent("boss_trigger_stun", actorId, $"element={elementId}");
            if (actorId == _bot.user_id) EmitBotCallout("机关破招成功，快趁僵直齐炸首领！");
        }

        private void ChooseMinionDir(BattleMinionDto m, ref MinionAi ai)
        {
            int mx = Mathf.FloorToInt(m.x), my = Mathf.FloorToInt(m.y);
            int tx = Mathf.FloorToInt(_player.x), ty = Mathf.FloorToInt(_player.y);
            if (m.role == "flanker")
            {
                DirDelta(_player.facing, out int pdx, out int pdy);
                tx = Mathf.Clamp(tx + pdx * 2, 1, W - 2);
                ty = Mathf.Clamp(ty + pdy * 2, 1, H - 2);
            }
            float best = -1e9f; float bdx = ai.dirX, bdy = ai.dirY;
            for (int d = 0; d < 4; d++)
            {
                int nx = mx + CardDirs[d, 0], ny = my + CardDirs[d, 1];
                if (!InBounds(nx, ny) || _grid[ny, nx] != 0 || HasBubbleAt(nx, ny)) continue;
                float sc = -Vector2.Distance(new Vector2(nx, ny), new Vector2(tx, ty)) * 3f;
                if (_blastField[ny, nx] <= 0.90f) sc -= 35f;
                else if (!float.IsPositiveInfinity(_blastField[ny, nx])) sc -= 6f;
                if (CardDirs[d, 0] == ai.dirX && CardDirs[d, 1] == ai.dirY) sc += 1.2f;
                sc += Rand01() * 0.8f;
                if (sc > best) { best = sc; bdx = CardDirs[d, 0]; bdy = CardDirs[d, 1]; }
            }
            ai.dirX = bdx; ai.dirY = bdy;
        }

        // --- Physics, bubbles, flames, rescue & win checks ---

        private void StepBubbles(float dt)
        {
            var explode = new List<BattleBubbleDto>();
            for (int i = 0; i < _bubbles.Count; i++)
            {
                var b = _bubbles[i];
                if (!string.IsNullOrEmpty(b.sliding_dir))
                {
                    DirDelta(b.sliding_dir, out int dx, out int dy);
                    float nx = b.x + dx * 9.0f * dt;
                    float ny = b.y + dy * 9.0f * dt;
                    int ngx = Mathf.FloorToInt(nx), ngy = Mathf.FloorToInt(ny);
                    bool hitOther = (ngx != b.grid_x || ngy != b.grid_y) && HasBubbleAt(ngx, ngy);
                    if (!InBounds(ngx, ngy) || _grid[ngy, ngx] != 0 || hitOther)
                    {
                        b.sliding_dir = ""; b.x = b.grid_x + 0.5f; b.y = b.grid_y + 0.5f;
                    }
                    else { b.x = nx; b.y = ny; b.grid_x = ngx; b.grid_y = ngy; }
                }
                b.fuse_sec -= dt;
                _bubbles[i] = b;
                if (b.fuse_sec <= 0f) explode.Add(b);
            }
            for (int i = 0; i < explode.Count; i++) DetonateById(explode[i].id);
        }

        private void DetonateById(int bubbleId)
        {
            int idx = -1;
            for (int i = 0; i < _bubbles.Count; i++) if (_bubbles[i].id == bubbleId) { idx = i; break; }
            if (idx < 0) return;
            var b = _bubbles[idx];
            _bubbles.RemoveAt(idx);

            LastSfxEvent = "bubble-burst";
            PushEvent("bubble_burst", b.owner_id, $"{b.grid_x},{b.grid_y}");
            AddFlame(b.grid_x, b.grid_y, b.owner_id);
            var chainedIds = new List<int>();
            for (int d = 0; d < 4; d++)
            {
                for (int s = 1; s <= b.power; s++)
                {
                    int gx = b.grid_x + CardDirs[d, 0] * s;
                    int gy = b.grid_y + CardDirs[d, 1] * s;
                    if (!InBounds(gx, gy) || _grid[gy, gx] == 1) break;
                    AddFlame(gx, gy, b.owner_id);
                    if (_grid[gy, gx] == 2)
                    {
                        _grid[gy, gx] = 0;
                        float roll = Rand01();
                        if (roll < 0.45f)
                        {
                            float k = Rand01();
                            string kind = k < 0.30f ? "capacity" : (k < 0.60f ? "power" : (k < 0.88f ? "speed" : "needle"));
                            _pickups.Add(new BattlePickupDto { id = _nextId++, grid_x = gx, grid_y = gy, kind = kind });
                        }
                        break;
                    }
                    for (int j = 0; j < _bubbles.Count; j++)
                        if (_bubbles[j].grid_x == gx && _bubbles[j].grid_y == gy)
                            chainedIds.Add(_bubbles[j].id);
                }
            }
            for (int i = 0; i < chainedIds.Count; i++) DetonateById(chainedIds[i]);
        }

        private void StepFlames(float dt)
        {
            for (int i = _flames.Count - 1; i >= 0; i--)
            {
                var f = _flames[i];
                if (_player.state == "alive" && Mathf.FloorToInt(_player.x) == f.x && Mathf.FloorToInt(_player.y) == f.y)
                {
                    _player.state = "trapped"; _player.trapped_sec = 4.0f; LastSfxEvent = "trapped";
                    PushEvent("player_trapped", _player.user_id, f.ownerId);
                }
                if (_bot.state == "alive" && Mathf.FloorToInt(_bot.x) == f.x && Mathf.FloorToInt(_bot.y) == f.y)
                {
                    _bot.state = "trapped"; _bot.trapped_sec = 4.0f;
                    PushEvent("player_trapped", _bot.user_id, f.ownerId);
                }
                if (f.ownerId != "boss")
                {
                    for (int m = _minions.Count - 1; m >= 0; m--)
                    {
                        var mn = _minions[m];
                        var ai = _minionAi[m];
                        if (ai.hurtCd <= 0f && Mathf.FloorToInt(mn.x) == f.x && Mathf.FloorToInt(mn.y) == f.y)
                        {
                            mn.hp--;
                            ai.hurtCd = 0.50f;
                            if (mn.hp <= 0)
                            {
                                _minions.RemoveAt(m); _minionAi.RemoveAt(m);
                                PushEvent("minion_defeated", f.ownerId, mn.kind);
                            }
                            else { _minions[m] = mn; _minionAi[m] = ai; }
                        }
                    }
                    if (_boss.active && (_boss.phase == "active" || _boss.phase == "bump") && _bossHurtCooldown <= 0f &&
                        Mathf.Abs(Mathf.FloorToInt(_boss.x) - f.x) <= 1 && Mathf.Abs(Mathf.FloorToInt(_boss.y) - f.y) <= 1)
                    {
                        _bossHurtCooldown = 0.55f;
                        _boss.hp = Mathf.Max(0, _boss.hp - 1);
                        _boss.phase = "bump";
                        _bossPhaseSec = 0.45f;
                        _boss.telegraph_sec = 0f;
                        _boss.pending_skill = "";
                        LastSfxEvent = "damage";
                        PushEvent("boss_hit", f.ownerId, $"hp={_boss.hp}");
                        if (_boss.hp <= 0)
                        {
                            _boss.phase = "defeat";
                            _phase = "finished";
                            _winnerTeam = 1;
                            LastSfxEvent = "victory";
                            PushEvent("boss_defeat", f.ownerId, _boss.name);
                        }
                    }
                }
                f.ttl -= dt;
                if (f.ttl <= 0f) _flames.RemoveAt(i);
                else _flames[i] = f;
            }
        }

        private void StepPickupsAndRescue()
        {
            ApplyPickupFor(ref _player);
            ApplyPickupFor(ref _bot);

            if (_player.state == "alive" && _bot.state == "trapped" && Vector2.Distance(new Vector2(_player.x, _player.y), new Vector2(_bot.x, _bot.y)) <= 0.72f)
            {
                if (_player.team_id == _bot.team_id)
                {
                    _bot.state = "alive"; _bot.trapped_sec = 0f; _botNeedleDelay = 0f; _player.rescues++;
                    LastSfxEvent = "rescued";
                    PushEvent("rescued", _player.user_id, _bot.user_id);
                    EmitBotEmote("thanks");
                }
                else
                {
                    _bot.state = "dead"; _bot.trapped_sec = 0f; _player.kills++;
                    LastSfxEvent = "eliminated";
                    PushEvent("popped", _player.user_id, _bot.user_id);
                }
            }
            else if (_bot.state == "alive" && _player.state == "trapped" && Vector2.Distance(new Vector2(_player.x, _player.y), new Vector2(_bot.x, _bot.y)) <= 0.72f)
            {
                if (_player.team_id == _bot.team_id)
                {
                    _player.state = "alive"; _player.trapped_sec = 0f; _bot.rescues++;
                    LastSfxEvent = "rescued";
                    PushEvent("rescued", _bot.user_id, _player.user_id);
                    EmitBotEmote("cheer");
                    EmitBotCallout("道友稳住，我来拉你一把！");
                }
                else
                {
                    _player.state = "dead"; _player.trapped_sec = 0f; _bot.kills++;
                    LastSfxEvent = "defeat";
                    PushEvent("popped", _bot.user_id, _player.user_id);
                    EmitBotEmote("cheer");
                }
            }
        }

        private void ApplyPickupFor(ref BattlePlayerDto p)
        {
            if (p.state != "alive") return;
            int gx = Mathf.FloorToInt(p.x), gy = Mathf.FloorToInt(p.y);
            for (int i = _pickups.Count - 1; i >= 0; i--)
            {
                var pk = _pickups[i];
                if (pk.grid_x != gx || pk.grid_y != gy) continue;
                if (pk.kind == "capacity") p.max_bubbles = Mathf.Min(6, p.max_bubbles + 1);
                else if (pk.kind == "power") p.power = Mathf.Min(6, p.power + 1);
                else if (pk.kind == "speed") p.speed = Mathf.Min(6.4f, p.speed + 0.45f);
                else if (pk.kind == "needle" && p.needles < MaxNeedles) p.needles++;
                p.pickups++;
                _pickups.RemoveAt(i);
                if (!p.is_bot) LastSfxEvent = "pickup";
                PushEvent("pickup", p.user_id, pk.kind);
            }
        }

        private void StepInputBuffer(float dt)
        {
            if (_bufferTtl <= 0f || string.IsNullOrEmpty(_bufferedCmd)) return;
            bool consumed = _bufferedCmd == "place_bubble" ? TryPlaceBubble(ref _player, false)
                : (_bufferedCmd == "use_needle" && TryUseNeedle(ref _player));
            if (consumed) { _bufferedCmd = ""; _bufferTtl = 0f; }
            else { _bufferTtl -= dt; if (_bufferTtl <= 0f) _bufferedCmd = ""; }
        }

        private void CheckWin()
        {
            if (_phase != "running") return;
            if (_mode == "coop_expedition")
            {
                if (_player.state == "dead" || _remainingSec <= 0f)
                {
                    _phase = "finished"; _winnerTeam = 0; LastSfxEvent = "defeat";
                    PushEvent("coop_failed", "system", "探险撤退");
                }
                return;
            }
            if (_player.state == "dead") { _phase = "finished"; _winnerTeam = 2; LastSfxEvent = "defeat"; }
            else if (_bot.state == "dead") { _phase = "finished"; _winnerTeam = 1; LastSfxEvent = "victory"; }
            else if (_remainingSec <= 0f) { _phase = "finished"; _winnerTeam = 0; }
        }

        private void StepActor(ref BattlePlayerDto p, string dir, float dt)
        {
            if (p.state == "trapped")
            {
                p.trapped_sec -= dt;
                if (p.trapped_sec <= 0f)
                {
                    p.state = "dead";
                    PushEvent("eliminated", p.user_id, "水泡爆裂淘汰");
                }
                return;
            }
            if (p.state != "alive" || string.IsNullOrEmpty(dir)) return;
            p.facing = dir;
            DirDelta(dir, out int dx, out int dy);
            float spd = p.speed > 0f ? p.speed : 4.2f;
            float dist = spd * dt;
            float nx = p.x + dx * dist;
            float ny = p.y + dy * dist;
            int gx = Mathf.FloorToInt(p.x), gy = Mathf.FloorToInt(p.y);
            int probeX = Mathf.FloorToInt(nx + dx * 0.34f);
            int probeY = Mathf.FloorToInt(ny + dy * 0.34f);
            bool aheadBlocked = !IsWalkableForActor(gx, gy, probeX, probeY);

            if (dx != 0)
            {
                float cy = gy + 0.5f;
                if (!aheadBlocked)
                {
                    if (Mathf.Abs(cy - p.y) <= 0.36f) ny = Mathf.MoveTowards(p.y, cy, dist * 0.85f);
                }
                else
                {
                    float fracY = p.y - gy;
                    if (fracY <= CornerSlideTol && IsWalkableForActor(gx, gy, gx, gy - 1) && IsWalkableForActor(gx, gy, gx + dx, gy - 1))
                    { p.y = Mathf.MoveTowards(p.y, (gy - 1) + 0.5f, dist * 0.95f); return; }
                    if ((1f - fracY) <= CornerSlideTol && IsWalkableForActor(gx, gy, gx, gy + 1) && IsWalkableForActor(gx, gy, gx + dx, gy + 1))
                    { p.y = Mathf.MoveTowards(p.y, (gy + 1) + 0.5f, dist * 0.95f); return; }
                }
            }
            else if (dy != 0)
            {
                float cx = gx + 0.5f;
                if (!aheadBlocked)
                {
                    if (Mathf.Abs(cx - p.x) <= 0.36f) nx = Mathf.MoveTowards(p.x, cx, dist * 0.85f);
                }
                else
                {
                    float fracX = p.x - gx;
                    if (fracX <= CornerSlideTol && IsWalkableForActor(gx, gy, gx - 1, gy) && IsWalkableForActor(gx, gy, gx - 1, gy + dy))
                    { p.x = Mathf.MoveTowards(p.x, (gx - 1) + 0.5f, dist * 0.95f); return; }
                    if ((1f - fracX) <= CornerSlideTol && IsWalkableForActor(gx, gy, gx + 1, gy) && IsWalkableForActor(gx, gy, gx + 1, gy + dy))
                    { p.x = Mathf.MoveTowards(p.x, (gx + 1) + 0.5f, dist * 0.95f); return; }
                }
            }

            probeX = Mathf.FloorToInt(nx + dx * 0.34f);
            probeY = Mathf.FloorToInt(ny + dy * 0.34f);
            if (IsWalkableForActor(gx, gy, probeX, probeY)) { p.x = nx; p.y = ny; }
        }

        private void AddFlame(int gx, int gy, string ownerId)
        {
            for (int i = 0; i < _flames.Count; i++)
            {
                var fl = _flames[i];
                if (fl.x == gx && fl.y == gy && fl.ttl >= 0.40f)
                {
                    fl.ttl = 0.45f; _flames[i] = fl; return;
                }
            }
            _flames.Add(new FlameOwner { x = gx, y = gy, ttl = 0.45f, ownerId = ownerId });
            for (int i = 0; i < _triggers.Count; i++)
            {
                var tr = _triggers[i];
                if (tr.grid_x == gx && tr.grid_y == gy)
                {
                    tr.active = true; tr.frame = (tr.frame + 1) % 4; _triggers[i] = tr;
                    if (ownerId != "boss") OnTriggerActivatedForBoss(ownerId, tr.element_id);
                }
            }
        }

        private bool IsWalkableForActor(int curX, int curY, int tx, int ty)
        {
            if (!InBounds(tx, ty) || _grid[ty, tx] != 0) return false;
            if (tx == curX && ty == curY) return true; // Allow exiting tile of newly placed bubble.
            return !HasBubbleAt(tx, ty);
        }

        private bool HasBubbleAt(int gx, int gy) => FindBubbleIndex(gx, gy) >= 0;

        private int FindBubbleIndex(int gx, int gy)
        {
            for (int i = 0; i < _bubbles.Count; i++)
                if (_bubbles[i].grid_x == gx && _bubbles[i].grid_y == gy) return i;
            return -1;
        }

        private bool HasHostileNear(int gx, int gy)
        {
            float cx = gx + 0.5f, cy = gy + 0.5f;
            for (int i = 0; i < _minions.Count; i++)
                if (Vector2.Distance(new Vector2(_minions[i].x, _minions[i].y), new Vector2(cx, cy)) <= 0.75f) return true;
            if (_boss.active && _boss.phase == "active" && Vector2.Distance(new Vector2(_boss.x, _boss.y), new Vector2(cx, cy)) <= 1.2f) return true;
            return false;
        }

        private int CountAdjacentCrates(int gx, int gy)
        {
            int c = 0;
            for (int d = 0; d < 4; d++)
            {
                int nx = gx + CardDirs[d, 0], ny = gy + CardDirs[d, 1];
                if (InBounds(nx, ny) && _grid[ny, nx] == 2) c++;
            }
            return c;
        }

        private bool HasClearRay(int x1, int y1, int x2, int y2)
        {
            if (x1 == x2)
            {
                int step = y2 > y1 ? 1 : -1;
                for (int y = y1 + step; y != y2; y += step)
                    if (!InBounds(x1, y) || _grid[y, x1] != 0) return false;
                return true;
            }
            if (y1 == y2)
            {
                int step = x2 > x1 ? 1 : -1;
                for (int x = x1 + step; x != x2; x += step)
                    if (!InBounds(x, y1) || _grid[y1, x] != 0) return false;
                return true;
            }
            return false;
        }

        private static bool InBounds(int x, int y) => x >= 0 && x < W && y >= 0 && y < H;

        private static void DirDelta(string dir, out int dx, out int dy)
        {
            switch (dir)
            {
                case "N": dx = 0; dy = -1; break;
                case "S": dx = 0; dy = 1; break;
                case "E": dx = 1; dy = 0; break;
                case "W": dx = -1; dy = 0; break;
                default: dx = 0; dy = 0; break;
            }
        }
    }
}
