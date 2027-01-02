using System;
using System.Collections;
using Linghu.Network;

namespace Linghu.Gameplay
{
    public sealed partial class LinghuGameApp
    {
#pragma warning disable 0649
        [Serializable] private struct Challenge
        {
            public string code, title, persona, difficulty, affix, puzzle_id;
            public int seconds, bubble_limit, revision;
            public bool advisor, banter;
            public bool Puzzle => !string.IsNullOrEmpty(puzzle_id);
        }
        [Serializable] private struct CatalogRequest { public string action, code; public Challenge template; }
        [Serializable] private struct CatalogResponse { public bool ok; public Challenge challenge; public Challenge[] challenges; }
#pragma warning restore 0649

        private static readonly string[] Prefixes = { "青竹", "月下", "金葫", "春风" };
        private static readonly string[] Suffixes = { "奇阵", "追影", "破局", "试剑" };
        private static readonly string[] Personas = { "trickster", "rusher", "farmer" };
        private static readonly string[] Levels = { "normal", "casual", "master" };
        private static readonly string[] Rules = { "chain_fire", "standard", "speed_festival", "treasure_drop" };
        private static readonly string[] FieldLabels = { "阵名上", "阵名下", "对手", "难度", "时长", "规则", "军师", "彩蛋" };
        private static readonly int[] Counts = { 4, 4, 3, 3, 3, 4, 2, 2 };
        private string _playedCode;

        private static string Describe(Challenge c)
        {
            if (c.Puzzle) return $"限用 {c.bubble_limit} 个泡泡，120 秒内清空木箱\n长按方向移动，放泡后及时避开十字水波。\n发给朋友，挑战同一版残局。";
            string style = c.persona == "rusher" ? "抢中压制" : c.persona == "farmer" ? "开箱发育" : "迂回诱敌";
            string level = c.difficulty == "master" ? "宗师" : c.difficulty == "casual" ? "陪练" : "常规";
            string rule = c.affix == "chain_fire" ? "火力加一" : c.affix == "speed_festival" ? "全员加速" :
                          c.affix == "treasure_drop" ? "双针开局" : "标准";
            return $"{style}  ·  {level}  ·  {c.seconds} 秒\n{rule}  ·  彩蛋{(c.banter ? "开" : "关")}\n" +
                (c.advisor ? "免费军师开，离线时本地接管" : "本地战术，无外部军师");
        }

        private void WorkshopHome()
        {
            OpenFeatureModal("战术工坊", "分享六位挑战码  ·  不计收益", "灵葫镇",
                "可单挑，也可邀一名好友迎战两名对手。\n选已存模板或限泡残局，或自定新规则。\n收到挑战码？在好友开黑页输入即可。",
                PartyIcon, "模板与残局", () => WorkshopCatalog("menu"));
            Alternate("创建模板", () => EditTemplate(new int[8], 0));
            EditorExtra("我的残局", MyPuzzles);
        }

        private void EditTemplate(int[] v, int step)
        {
            var c = new Challenge { title = Prefixes[v[0]] + Suffixes[v[1]], persona = Personas[v[2]],
                difficulty = Levels[v[3]], seconds = 60 + v[4]*30, affix = Rules[v[5]], advisor = v[6] == 1, banter = v[7] == 0 };
            OpenFeatureModal("创建模板", $"第 {step+1} / 8 项   ·   {FieldLabels[step]}   ·   {c.title}",
                "双方规则相同", Describe(c), PartyIcon, step == 7 ? "保存并取码" : "下一项", () =>
                {
                    if (step == 7) WorkshopCatalog("save", c);
                    else EditTemplate(v, step + 1);
                });
            Alternate("切换" + FieldLabels[step], () => { v[step] = (v[step]+1) % Counts[step]; EditTemplate(v, step); });
        }

        private void WorkshopCatalog(string action, Challenge c = default)
        {
            OpenFeatureModal("战术工坊", "正在连接", "灵葫镇", "正在核对挑战码…", PartyIcon, "请稍候", null);
            Alternate("取消", CloseFeatureModal);
            btnFeatureModalConfirm.interactable = false;
            StartCoroutine(ExchangeChallenges(++_partyGeneration, new CatalogRequest { action = action, template = c }));
        }

        private IEnumerator ExchangeChallenges(int generation, CatalogRequest request)
        {
            if (_loggingIn) yield return new UnityEngine.WaitUntil(() => !_loggingIn);
            if (string.IsNullOrEmpty(networkClient.AuthToken)) yield return LoginAsync();
            if (generation != _partyGeneration) yield break;
            CatalogResponse result = default;
            if (!string.IsNullOrEmpty(networkClient.AuthToken))
                yield return networkClient.PostJson<CatalogRequest, CatalogResponse>("/api/v1/workshop/challenges", request,
                    (ok, data, _) => { if (ok) result = data; });
            if (generation != _partyGeneration) yield break;
            CloseFeatureModal();
            if (!result.ok) { SetStatus("工坊连接或保存失败，请检查登录和模板数量"); yield break; }
            if (request.action == "save") ShowChallenge(result.challenge);
            else if (result.challenges != null && result.challenges.Length > 0) BrowseChallenges(result.challenges, 0);
            else WorkshopHome();
        }

        private void BrowseChallenges(Challenge[] items, int index)
        {
            var c = items[index];
            OpenFeatureModal(c.title, $"第 {index+1} / {items.Length} 项  ·  挑战码 {c.code}", c.Puzzle ? "限泡残局" : "我的模板",
                Describe(c), PartyIcon, "选择挑战", () => ShowChallenge(c));
            Alternate("下一项", () => BrowseChallenges(items, (index+1) % items.Length));
        }

        private void ShowChallenge(Challenge c)
        {
            OpenFeatureModal(c.title, "挑战码 " + c.code + "  ·  同码同图  ·  不计收益", c.Puzzle ? "残局挑战" : "战术挑战",
                Describe(c), PartyIcon, c.Puzzle ? "开始破阵" : "单人挑战", () => LaunchChallenge(c, false));
            if (c.Puzzle) Alternate("分享挑战", () => _platform.ShareFriendRoomInvite(c.code, "workshop_puzzle"));
            else Alternate("邀请搭档", () => { CloseFeatureModal(); LaunchChallenge(c, true); });
        }

        private void LaunchChallenge(Challenge c, bool duo)
        {
            _citySelection = 0;
            if (AwaitCity(c.Puzzle ? "workshop_puzzle" : "classic_pvp", () => LaunchChallenge(c, duo))) return;
            if (!c.Puzzle)
            {
                RequestParty("create", new PartyRequest { challenge_code = c.code, friend_room = duo });
                return;
            }
            OpenFeatureModal("残局挑战", "正在连接", "限泡残局", "正在核对残局版本…", PartyIcon, "请稍候", null);
            Alternate("取消", CloseFeatureModal);
            btnFeatureModalConfirm.interactable = false;
            int generation = ++_partyGeneration;
            StartCoroutine(networkClient.PostJson<PartyRequest, WorkshopPlayRespDto>("/api/v1/workshop/play",
                new PartyRequest { challenge_code = c.code }, (ok, result, _) =>
                {
                    if (generation != _partyGeneration) return;
                    CloseFeatureModal();
                    if (!ok || !result.ok) { SetStatus("残局不可用，请重新选关"); return; }
                    _playedCode = c.code;
                    _activeRoomId = result.room_id;
                    EnterBattleUi();
                    networkClient.ConnectBattle(result.battle_ws_url, result.room_id, result.ticket);
                }));
        }
    }
}
