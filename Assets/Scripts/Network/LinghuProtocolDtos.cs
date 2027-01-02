using System;

namespace Linghu.Network
{
    // All DTOs are strictly Unity JsonUtility-compatible flat arrays/structs (zero dynamic maps).

    [Serializable]
    public struct FairplayRedlinesDto
    {
        public bool zero_pay_to_win;
        public bool zero_gacha;
        public bool zero_stamina_gate;
        public bool zero_forced_daily;
        public bool zero_p2w_leaderboard;
        public bool pass_never_expires;
        public bool no_forced_interstitial_ads;
    }

    [Serializable]
    public struct HeroDefDto
    {
        public string hero_id;
        public string name;
        public string title;
        public string portrait_key;
        public bool free_unlock;
        public float base_speed;
        public int base_bubbles;
        public int base_power;
        public int combat_bonus;
    }

    [Serializable]
    public struct ModeDefDto
    {
        public string mode_id;
        public string name;
        public string summary;
        public int min_players;
        public int max_players;
        public int duration_sec;
    }

    [Serializable]
    public struct AffixDefDto
    {
        public string affix_id;
        public string name;
        public string description;
        public bool symmetric;
    }

    [Serializable]
    public struct ShopItemDto
    {
        public string item_id;
        public string name;
        public string category;
        public string tier;
        public string hero_id;
        public string asset_key;
        public int price_jade;
        public int combat_bonus;
        public bool is_gacha;
        public bool team_shared_visual;
        public bool host_shared_dlc;
        public bool giftable;
        public bool trial_eligible;
        public bool consumable;
        public int pass_days;
    }

    [Serializable]
    public struct ChoiceBoxDefDto
    {
        public string box_id;
        public string name;
        public string[] candidate_ids;
        public int price_jade;
        public int combat_bonus;
        public bool is_gacha;
    }

    [Serializable]
    public struct ExpeditionChapterDefDto
    {
        public string chapter_id;
        public string name;
        public string boss_name;
        public bool free_access;
        public string required_dlc_item_id;
        public bool host_shared_dlc;
    }

    [Serializable]
    public struct BundleDefDto
    {
        public string bundle_id;
        public string name;
        public string[] item_ids;
        public int discount_percent;
        public int combat_bonus;
        public bool is_gacha;
    }

    [Serializable]
    public struct PassTierDto
    {
        public int level;
        public int required_xp;
        public int free_coins;
        public string premium_item_id;
        public int premium_coins;
    }

    [Serializable]
    public struct TravelPassDto
    {
        public string pass_id;
        public string name;
        public bool never_expires;
        public int price_jade;
        public int combat_bonus;
        public PassTierDto[] tiers;
    }

    [Serializable]
    public struct SeasonDefDto
    {
        public string season_id;
        public int cycle_order;
        public string name;
        public string theme_affix;
        public string badge_id;
        public string badge_name;
        public int max_points;
    }

    [Serializable]
    public struct CatalogDto
    {
        public FairplayRedlinesDto redlines;
        public HeroDefDto[] heroes;
        public ModeDefDto[] modes;
        public AffixDefDto[] affixes;
        public ShopItemDto[] shop_items;
        public BundleDefDto[] bundles;
        public ChoiceBoxDefDto[] choice_boxes;
        public ExpeditionChapterDefDto[] expedition_chapters;
        public SeasonDefDto[] seasons;
        public TravelPassDto[] travel_pass;
    }

    [Serializable]
    public struct LoginReqDto
    {
        public string channel_ticket;
        public string user_id;
        public string nickname;
        public string platform;
    }

    [Serializable]
    public struct PassProgressDto
    {
        public string pass_id;
        public int xp;
        public bool unlocked;
        public int[] claimed_free_lvls;
        public int[] claimed_prem_lvls;
    }

    [Serializable]
    public struct CompanionProgressDto
    {
        public string companion_id;
        public int matches;
        public int stage;
    }

    [Serializable]
    public struct UserProfileDto
    {
        public string user_id;
        public string nickname;
        public string platform;
        public int save_version;
        public string selected_hero_id;
        public string equipped_bubble;
        public string equipped_outfit;
        public string equipped_resonance;
        public string equipped_frame;
        public string equipped_companion;
        public string equipped_mount_skin;
        public string equipped_dye;
        public bool competitive_clarity_mode;
        public int jade_balance;
        public int cosmetic_coins;
        public string[] owned_items;
        public bool ad_free_card_owned;
        public string active_pass_id;
        public bool pass_unlocked;
        public int pass_xp;
        public int[] claimed_free_lvls;
        public int[] claimed_prem_lvls;
        public PassProgressDto[] pass_progresses;
        public CompanionProgressDto[] companion_progresses;
        public string trial_item_id;
        public long trial_expires_unix;
        public string[] trial_used_items;
        public string single_match_trial_item;
        public long party_pass_expires_unix;
        public string party_trial_week_key;
        public int party_trial_used;
        public string sworn_partner_id;
        public int firework_stock;
        public int golden_scroll_stock;
        public string firework_gift_week_key;
        public int firework_gift_coins;
        public string weekly_ad_week_key;
        public int weekly_ad_claims;
        public int season_term;
        public int season_points;
        public string[] unlocked_badges;
        public string retro_target_season_id;
        public int retro_points;
        public int reservoir_coins;
        public int matches_played;
        public int matches_won;
        public int total_kills;
        public int total_rescues;
    }

    [Serializable]
    public struct ProfileSaveReqDto
    {
        public int expected_version;
        public string selected_hero_id;
        public string equipped_bubble;
        public string equipped_outfit;
        public string equipped_resonance;
        public string equipped_frame;
        public string equipped_companion;
        public string equipped_mount_skin;
        public string equipped_dye;
        public bool competitive_clarity_mode;
    }

    [Serializable]
    public struct ProfileRespDto
    {
        public bool ok;
        public UserProfileDto profile;
    }

    [Serializable]
    public struct LoginRespDto
    {
        public bool ok;
        public string token;
        public UserProfileDto profile;
    }

    [Serializable]
    public struct RoomCreateReqDto
    {
        public string mode;
        public string map_id;
        public string affix;
        public string secondary_affix;
        public string expedition_chapter;
        public bool use_golden_scroll;
        public string public_duel_title;
        public string bot_difficulty;
    }

    [Serializable]
    public struct RoomMemberDto
    {
        public string user_id;
        public string nickname;
        public string hero_id;
        public string bubble_skin_id;
        public string outfit_id;
        public string resonance_id;
        public string companion_id;
        public int companion_stage;
        public string mount_skin_id;
        public string dye_id;
        public string sworn_partner_id;
        public int team_id;
        public bool ready;
    }

    [Serializable]
    public struct LobbyRoomDto
    {
        public string room_id;
        public string host_user_id;
        public string mode;
        public string map_id;
        public string affix;
        public string secondary_affix;
        public string expedition_chapter;
        public string status;
        public string team_resonance_skin;
        public bool host_shared_dlc;
        public bool golden_duel_pending;
        public bool golden_duel_active;
        public string public_duel_title;
        public string bot_difficulty;
        public int firework_count;
        public RoomMemberDto[] members;
    }

    [Serializable]
    public struct RoomRespDto
    {
        public bool ok;
        public LobbyRoomDto room;
    }

    [Serializable]
    public struct RoomStartReqDto
    {
        public string room_id;
    }

    [Serializable]
    public struct MemberTicketDto
    {
        public string user_id;
        public string ticket;
    }

    [Serializable]
    public struct RoomStartRespDto
    {
        public bool ok;
        public string room_id;
        public string battle_ws_url;
        public string ticket;
        public MemberTicketDto[] member_tickets;
        public string team_resonance_skin;
        public bool host_shared_dlc;
        public string secondary_affix;
        public string expedition_chapter;
        public bool golden_duel_active;
        public string bot_difficulty;
    }

    [Serializable]
    public struct ShopPurchaseReqDto
    {
        public string receipt_id;
        public string item_id;
        public string bundle_id;
        public string choice_box_id;
        public string chosen_item_id;
        public string gift_to_user_id;
    }

    [Serializable]
    public struct ShopPurchaseRespDto
    {
        public bool ok;
        public int charged_jade;
        public string[] granted_ids;
        public int combat_bonus;
        public UserProfileDto profile;
    }

    [Serializable]
    public struct AdRewardReqDto
    {
        public string ad_type;
        public string ad_slot;
        public string target_item_id;
        public string mode;
    }

    [Serializable]
    public struct AdRewardRespDto
    {
        public bool ok;
        public string ad_slot;
        public bool ad_skipped;
        public int coins_granted;
        public string trial_granted;
        public bool revive_granted;
        public int weekly_used;
        public int weekly_cap;
        public int combat_bonus;
        public UserProfileDto profile;
    }

    [Serializable]
    public struct PassActionReqDto
    {
        public string pass_id;
    }

    [Serializable]
    public struct PassSelectRespDto
    {
        public bool ok;
        public string active_pass_id;
        public bool never_expires;
        public UserProfileDto profile;
    }

    [Serializable]
    public struct PassClaimRespDto
    {
        public bool ok;
        public string pass_id;
        public bool never_expires;
        public int granted_coins;
        public string[] granted_items;
        public UserProfileDto profile;
    }

    [Serializable]
    public struct WardrobeTrialReqDto
    {
        public string item_id;
    }

    [Serializable]
    public struct WardrobeTrialRespDto
    {
        public bool ok;
        public string trial_item_id;
        public long trial_expires_unix;
        public bool used_party_quota;
        public bool permanent_granted;
        public UserProfileDto profile;
    }

    [Serializable]
    public struct OutfitCodeRespDto
    {
        public bool ok;
        public string outfit_code;
    }

    [Serializable]
    public struct CopyOutfitReqDto
    {
        public string outfit_code;
        public bool confirm_purchase;
        public string receipt_id;
    }

    [Serializable]
    public struct CopyOutfitRespDto
    {
        public bool ok;
        public bool preview_only;
        public string[] missing_items;
        public int original_jade;
        public int discount_jade;
        public int discount_percent;
        public int charged_jade;
        public string[] granted_items;
        public int combat_bonus;
        public UserProfileDto profile;
    }

    [Serializable]
    public struct SwornPactReqDto
    {
        public string partner_user_id;
    }

    [Serializable]
    public struct SwornPactRespDto
    {
        public bool ok;
        public string partner_user_id;
        public int combat_bonus;
        public UserProfileDto profile;
    }

    [Serializable]
    public struct FireworkReqDto
    {
        public string room_id;
    }

    [Serializable]
    public struct FireworkRespDto
    {
        public bool ok;
        public string room_id;
        public int firework_count;
        public int gifted_members;
        public int weekly_cap;
        public UserProfileDto profile;
    }

    [Serializable]
    public struct BattleCmdDto
    {
        public string cmd;
        public string dir;
        public int seq;
        public string emote_id;
    }

    [Serializable]
    public struct BattlePlayerDto
    {
        public string user_id;
        public string nickname;
        public string hero_id;
        public string bubble_skin_id;
        public string outfit_id;
        public string companion_id;
        public int companion_stage;
        public string mount_skin_id;
        public bool mount_visual_active;
        public string dye_id;
        public string sworn_partner_id;
        public int team_id;
        public bool is_bot;
        public bool connected;
        public float x;
        public float y;
        public string facing;
        public string state;
        public float trapped_sec;
        public int shield_ticks, combo_ticks;
        public bool combo_ready, combo_used;
        public float speed;
        public int max_bubbles;
        public int power;
        public int needles;
        public bool carrying_bun;
        public int kills;
        public int rescues;
        public int bond_rescues;
        public bool coop_revive_used;
        public int pickups;
        public int boss_damage;
        public int bun_delivered;
        public string last_emote;
    }

    [Serializable]
    public struct BattleEventDto
    {
        public int tick;
        public string kind;
        public string actor_id;
        public string detail;
    }

    [Serializable]
    public struct BattleBubbleDto
    {
        public int id;
        public string owner_id;
        public string skin_id;
        public int grid_x;
        public int grid_y;
        public float x;
        public float y;
        public int power;
        public float fuse_sec;
        public string sliding_dir;
    }

    [Serializable]
    public struct BattleFlameDto
    {
        public int grid_x;
        public int grid_y;
        public float ttl_sec;
    }

    [Serializable]
    public struct BattlePickupDto
    {
        public int id;
        public int grid_x;
        public int grid_y;
        public string kind;
    }

    [Serializable]
    public struct BattleCrateDto
    {
        public int grid_x;
        public int grid_y;
        public bool pushable;
    }

    [Serializable]
    public struct BattleTriggerDto
    {
        public int element_id;
        public int grid_x;
        public int grid_y;
        public int frame;
        public bool active;
        public string kind;
    }

    [Serializable]
    public struct BattleBunDto
    {
        public int id;
        public int grid_x;
        public int grid_y;
        public string holder_id;
    }

    [Serializable]
    public struct BattleBossDto
    {
        public bool active;
        public string id;
        public string name;
        public string phase;
        public float x;
        public float y;
        public int hp;
        public int max_hp;
        public bool enraged;
        public float telegraph_sec;
        public string pending_skill;
        public int skill_target_x;
        public int skill_target_y;
        public string tactic;
    }

    [Serializable]
    public struct BattleMinionDto
    {
        public int id;
        public string kind;
        public string role;
        public bool has_secondary_coat;
        public float x;
        public float y;
        public int hp;
    }

    [Serializable]
    public struct GridCoordDto
    {
        public int x;
        public int y;
    }

    [Serializable]
    public struct ActiveSeasonInfoDto
    {
        public int season_term;
        public int cycle_index;
        public string season_id;
        public string name;
        public string theme_affix;
        public string badge_id;
        public string badge_name;
        public int max_points;
        public long ends_at_unix;
        public bool never_expires;
    }

    [Serializable]
    public struct SeasonStateRespDto
    {
        public bool ok;
        public ActiveSeasonInfoDto active_season;
        public SeasonDefDto[] seasons;
        public int season_points;
        public string retro_target_season_id;
        public int retro_points;
        public string[] unlocked_badges;
    }

    [Serializable]
    public struct SeasonRetroReqDto
    {
        public string season_id;
    }

    [Serializable]
    public struct SeasonRetroRespDto
    {
        public bool ok;
        public string retro_target_season_id;
        public string badge_name;
        public UserProfileDto profile;
    }

    [Serializable]
    public struct CupMatchDto
    {
        public string match_id;
        public string round_name;
        public string team_a;
        public string team_b;
        public string status;
        public string winner;
    }

    [Serializable]
    public struct CupPredictionDto
    {
        public string match_id;
        public string user_id;
        public string picked_team;
        public bool hit;
    }

    [Serializable]
    public struct ChampionShowcaseDto
    {
        public string user_id;
        public string nickname;
        public string hero_id;
        public string outfit_code;
        public int matches_won;
        public string tagline;
    }

    [Serializable]
    public struct CupStateRespDto
    {
        public bool ok;
        public bool zero_gambling;
        public CupMatchDto[] matches;
        public CupPredictionDto[] my_predictions;
        public ChampionShowcaseDto[] champions;
    }

    [Serializable]
    public struct CupPredictReqDto
    {
        public string match_id;
        public string picked_team;
    }

    [Serializable]
    public struct CupPredictRespDto
    {
        public bool ok;
        public string match_id;
        public string picked_team;
        public int stake_cost;
        public bool gambling;
    }

    [Serializable]
    public struct ShowcaseRegisterReqDto
    {
        public string tagline;
    }

    [Serializable]
    public struct ShowcaseRegisterRespDto
    {
        public bool ok;
        public ChampionShowcaseDto entry;
        public ChampionShowcaseDto[] champions;
    }

    [Serializable]
    public struct WorkshopPuzzleDto
    {
        public string challenge_code;
        public string puzzle_id;
        public string author_user_id;
        public string author_name;
        public string title;
        public string hint;
        public string tile_theme;
        public string status;
        public int spec_revision;
        public int bubble_limit;
        public GridCoordDto[] crates;
        public GridCoordDto[] walls;
        public int plays;
        public int clears;
        public int likes;
        public string[] cleared_by;
        public string[] liked_by;
    }

    [Serializable]
    public struct WorkshopListRespDto
    {
        public bool ok;
        public WorkshopPuzzleDto[] puzzles;
    }

    [Serializable]
    public struct WorkshopSaveReqDto
    {
        public int spec_revision;
        public string puzzle_id;
        public string title;
        public string hint;
        public string tile_theme;
        public int bubble_limit;
        public GridCoordDto[] crates;
        public GridCoordDto[] walls;
    }

    [Serializable]
    public struct WorkshopSaveRespDto
    {
        public bool ok;
        public WorkshopPuzzleDto puzzle;
    }

    [Serializable]
    public struct WorkshopPlayReqDto
    {
        public int spec_revision;
        public string puzzle_id;
        public bool is_author_verify;
    }

    [Serializable]
    public struct WorkshopPlayRespDto
    {
        public bool ok;
        public string room_id;
        public string puzzle_id;
        public bool is_author_verify;
        public string battle_ws_url;
        public string ticket;
    }

    [Serializable]
    public struct WorkshopLikeReqDto
    {
        public string puzzle_id;
    }

    [Serializable]
    public struct WorkshopLikeRespDto
    {
        public bool ok;
        public string puzzle_id;
        public int likes;
    }

    [Serializable]
    public struct BattleSnapshotDto
    {
        public string type;
        public int tick;
        public string room_id;
        public string mode;
        public string map_id;
        public string affix;
        public string secondary_affix;
        public string expedition_chapter;
        public string team_resonance_skin;
        public bool golden_duel_active;
        public string public_duel_title;
        public string bot_difficulty;
        public int fireworks_cast;
        public string puzzle_id;
        public string workshop_tile_theme;
        public int bubbles_remaining;
        public int grid_width;
        public int grid_height;
        public string phase;
        public int winner_team;
        public float remaining_sec;
        public int wave;
        public int team1_score;
        public int team2_score;
        public BattlePlayerDto[] players;
        public BattleBubbleDto[] bubbles;
        public BattleFlameDto[] flames;
        public BattlePickupDto[] pickups;
        public GridCoordDto[] walls;
        public BattleCrateDto[] crates;
        public BattleTriggerDto[] triggers;
        public BattleBunDto[] buns;
        public BattleBossDto boss;
        public BattleMinionDto[] minions;
        public BattleEventDto[] events;
    }
}
