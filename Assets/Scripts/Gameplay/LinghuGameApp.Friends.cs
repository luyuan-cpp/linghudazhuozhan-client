using System;
using System.Collections;
using System.Text.RegularExpressions;
using Linghu.Art;
using Linghu.Network;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Linghu.Gameplay
{
    public sealed partial class LinghuGameApp
    {
        private const string PartyIcon = "ui/spring-mode-badges-v1/classic.png";
        [Serializable] private struct PartyRequest
        {
            public bool friend_room, ready, two_vs_two, decline;
            public string partner_id, challenge_code;
            public int team_revision;
            public string room_code, room_id, mode, map_id, affix;
        }

#pragma warning disable 0649
        [Serializable] private struct PartyRoom
        {
            public string room_code, room_id, host_user_id, mode, map_id, status, affix;
            public RoomMemberDto[] members;
            public Challenge practice;
            public bool two_vs_two;
            public int team_revision, round, jade_wins, red_wins, draws;
        }
        [Serializable] private struct PartyResponse { public bool ok, pending; public PartyRoom room; public Challenge challenge; }
#pragma warning restore 0649

        private PartyRoom _party, _series;
        private Button _rematchButton;
        private Vector2 _originalClose;

        private void ConfigureRematch(BattleSnapshotDto snap)
        {
            if (string.IsNullOrEmpty(_series.room_id) || snap.room_id != _series.room_id) return;
            if (_rematchButton == null)
            {
                var rect = (RectTransform)btnSettlementClose.transform;
                _originalClose = rect.anchoredPosition;
                _rematchButton = Instantiate(btnSettlementClose, rect.parent);
                _rematchButton.name = "PartyRematch";
                _rematchButton.GetComponentInChildren<TMP_Text>(true).text = "原班再战";
                _rematchButton.onClick = new Button.ButtonClickedEvent();
                _rematchButton.onClick.AddListener(() =>
                {
                    if (!_matchFinished || string.IsNullOrEmpty(_series.room_id)) return;
                    string id = _series.room_id;
                    _series = default;
                    ReturnToLobby();
                    BeginRematch(id);
                });
            }
            var close = (RectTransform)btnSettlementClose.transform;
            var gap = Vector2.right * (close.rect.width * .54f);
            close.anchoredPosition = _originalClose - gap;
            ((RectTransform)_rematchButton.transform).anchoredPosition = _originalClose + gap;
            _rematchButton.gameObject.SetActive(true);
            if (settlementText != null)
            {
                int jade = _series.jade_wins + (snap.winner_team == 1 ? 1 : 0);
                int red = _series.red_wins + (snap.winner_team == 2 ? 1 : 0);
                settlementText.text += $"   第 {_series.round} 局   青 {jade} 比 {red} 朱";
            }
        }

        private void BeginRematch(string id)
        {
            if (!AwaitCity("classic_pvp", () => BeginRematch(id)))
                RequestParty("rematch", new PartyRequest { room_id = id });
        }

        private void ResetSeries()
        {
            _playedCode = null;
            if (_rematchButton != null)
            {
                _rematchButton.gameObject.SetActive(false);
                ((RectTransform)btnSettlementClose.transform).anchoredPosition = _originalClose;
            }
            if (_matchFinished && !string.IsNullOrEmpty(_series.room_id))
                StartCoroutine(networkClient.PostJson<PartyRequest, PartyResponse>("/api/v1/rooms/rematch",
                    new PartyRequest { room_id = _series.room_id, decline = true }, null));
            _series = default;
        }
        private int _partyGeneration, _inviteMap;
        private bool _partyBusy;
        private string _codeInput;
        private TouchScreenKeyboard _numberKeyboard;

        private static string GuestId()
        {
            const string key = "linghu.sandbox.user";
            if (!PlayerPrefs.HasKey(key))
            {
                PlayerPrefs.SetString(key, "guest_" + Guid.NewGuid().ToString("N").Substring(0, 16));
                PlayerPrefs.Save();
            }
            return PlayerPrefs.GetString(key);
        }

        private void PartyMenu()
        {
            OpenFeatureModal("好友开黑", "好友房 · 2 至 4 人", "六位房间码",
                "切换模式可选 2v2 组队。\n全员准备后，由房主开战。\n可输入房间码或工坊挑战码。",
                PartyIcon, "创建房间", () => { _inviteMap = _citySelection * 2; PickPartyMap(); });
            Alternate("输入房间码", () => CodeEntry(""));
        }

        private void Alternate(string label, Action action)
        {
            _cycleCity = action;
            btnFeatureModalCancel.GetComponentInChildren<TMP_Text>(true).text = label;
        }

        private void PickPartyMap()
        {
            bool coop = _inviteMap == ClassicCities.Length * 2;
            bool duo = _inviteMap % 2 == 1;
            string id = coop ? "exploration" : ClassicCities[_inviteMap / 2];
            var city = CityCatalog.Find(remoteLoader.cityCatalogJson, id);
            string mode = coop ? "coop_expedition" : "classic_pvp";
            OpenFeatureModal("创建房间", coop ? "合作探险" : duo ? "2v2 组队 · 满四人开战" : "经典竞技 · 下个模式为 2v2", city.city_name,
                city.city_name + "\n先备好地图，再邀请好友。\n房间码有效期 15 分钟。", PartyIcon, "确认建房", () =>
                {
                    if (!coop) _citySelection = _inviteMap / 2;
                    PrepareParty(new PartyRequest { friend_room = true, two_vs_two = duo, mode = mode, map_id = MapId(mode),
                        affix = coop ? "treasure_drop" : "chain_fire" });
                });
            Alternate("切换模式", () => { _inviteMap = (_inviteMap + 1) % (ClassicCities.Length * 2 + 1); PickPartyMap(); });
        }

        private void CodeEntry(string seed)
        {
            OpenFeatureModal("加入房间", "输入六位房间码或挑战码", "好友邀请", "", PartyIcon, "加入房间", null);
            _codeInput = seed;
            if (TouchScreenKeyboard.isSupported && seed.Length == 0)
                _numberKeyboard = TouchScreenKeyboard.Open("", TouchScreenKeyboardType.NumberPad, false, false, false, false, "六位房间码", 6);
            Alternate("粘贴房间码", () =>
            {
                string digits = Regex.Match(GUIUtility.systemCopyBuffer ?? "", @"(?<![0-9])[1-9][0-9]{5}(?![0-9])").Value;
                if (_numberKeyboard != null) _numberKeyboard.text = digits;
                _codeInput = digits;
                RefreshCode();
            });
            RefreshCode();
        }

        private void ReadCode()
        {
            if (_codeInput == null) return;
            string old = _codeInput;
            if (_numberKeyboard != null)
                _codeInput = Regex.Replace(_numberKeyboard.text, "[^0-9]", "");
            else foreach (char digit in UnityEngine.Input.inputString)
            {
                if (digit == '\b' && _codeInput.Length > 0) _codeInput = _codeInput.Substring(0, _codeInput.Length - 1);
                if (digit >= '0' && digit <= '9' && _codeInput.Length < 6) _codeInput += digit;
            }
            if (old != _codeInput) RefreshCode();
        }

        private void RefreshCode()
        {
            string code = _codeInput;
            featureModalBodyText.text = "房间码或挑战码\n" + code.PadRight(6, '_') + "\n确认后检查地图资源";
            btnFeatureModalConfirm.interactable = code.Length == 6 && code[0] != '0';
            _featureModalAction = () => RequestParty("lookup", new PartyRequest { room_code = code });
        }

        private void PrepareParty(PartyRequest request)
        {
            if (!AwaitCity(request.mode, () => PrepareParty(request)))
                RequestParty(request.friend_room ? "create" : "join", request);
        }

        private void RequestParty(string route, PartyRequest request)
        {
            OpenFeatureModal("好友开黑", "正在连接", "好友房", "正在检查房间，请稍候…", PartyIcon, "连接中", null);
            btnFeatureModalConfirm.interactable = false;
            StartCoroutine(ExchangeParty(++_partyGeneration, route, request));
        }

        private IEnumerator ExchangeParty(int generation, string route, PartyRequest request)
        {
            if (_loggingIn) yield return new WaitUntil(() => !_loggingIn);
            if (string.IsNullOrEmpty(networkClient.AuthToken)) yield return LoginAsync();
            if (generation != _partyGeneration) yield break;
            if (string.IsNullOrEmpty(networkClient.AuthToken)) { CloseFeatureModal(); yield break; }
            PartyResponse response = default;
            for (int attempt = 0; attempt < 8; attempt++)
            {
                response = default;
                yield return networkClient.PostJson<PartyRequest, PartyResponse>("/api/v1/rooms/" + route, request,
                    (ok, data, _) => { if (ok) response = data; });
                if (route != "rematch" || !response.pending || generation != _partyGeneration) break;
                yield return new WaitForSecondsRealtime(0.4f);
                if (generation != _partyGeneration) yield break;
            }
            if (generation != _partyGeneration)
            {
                if (response.ok && !response.pending && route != "lookup") LeaveParty(response.room.room_id);
                yield break;
            }
            CloseFeatureModal();
            if (!response.ok || response.pending)
            {
                if (route == "rematch")
                {
                    OpenFeatureModal("原班再战", "再战未确认", "好友房", "请等待上局结算后重试。\n若有人离开或已超过三分钟，请重新建房。", PartyIcon,
                        "重试", () => BeginRematch(request.room_id));
                    Alternate("重新建房", () => { CloseFeatureModal(); PartyMenu(); });
                }
                else SetStatus("房间已满、房间码无效或连接失败，请重试");
                yield break;
            }
            if (route == "lookup")
            {
                if (!string.IsNullOrEmpty(response.challenge.code)) { ShowChallenge(response.challenge); yield break; }
                request.room_id = response.room.room_id;
                request.mode = response.room.mode;
                _citySelection = Math.Max(0, Array.IndexOf(ClassicCities, response.room.map_id));
                if (MapId(request.mode) != response.room.map_id) { SetStatus("请更新地图"); yield break; }
                PrepareParty(request);
                yield break;
            }
            _party = response.room;
            OpenFeatureModal("好友房", "", "", "", PartyIcon, "准备", null);
            RefreshParty();
            if (route == "create" && !request.friend_room && !string.IsNullOrEmpty(_party.practice.code))
            {
                yield return PartyAction(_partyGeneration, "start");
                if (string.IsNullOrEmpty(_party.room_id)) yield break;
                CloseFeatureModal();
                SetStatus("挑战启动失败，请稍后重试");
                yield break;
            }
            StartCoroutine(WatchParty(_partyGeneration));
        }

        private bool PartyHost => _party.host_user_id == _profile.user_id;
        private bool CanStartParty => _party.members.Length >= (_party.two_vs_two ? 4 : 2) && Array.TrueForAll(_party.members, m => m.ready);
        private bool MyReady => Array.Exists(_party.members, m => m.user_id == _profile.user_id && m.ready);

        private void RefreshParty()
        {
            bool again = _party.round > 1;
            int ready = Array.FindAll(_party.members, m => m.ready).Length;
            featureModalSubtitleText.text = again
                ? $"第 {_party.round} 局   ·   青 {_party.jade_wins} 比 {_party.red_wins} 朱   ·   平 {_party.draws}   ·   已确认 {ready}/{_party.members.Length}"
                : $"房间码  {_party.room_code}    ·    {_party.members.Length}/4    ·    关闭即退出";
            bool full = _party.two_vs_two && _party.members.Length == 4;
            bool practice = !string.IsNullOrEmpty(_party.practice.code);
            if (practice)
                featureModalSubtitleText.text = $"房间码  {_party.room_code}    ·    {_party.members.Length}/2   ·   两人对战双 AI";
            featureModalCaptionText.text = _party.two_vs_two ? (full ? "2v2 · 换队需重新准备" : "2v2 · 等待满员")
                : PartyHost ? "我是房主" : "等待房主开战";
            if (again)
            {
                featureModalCaptionText.text = "原班再战 · 离开即解散";
                Alternate("退出再战", () => { if (!_partyBusy) CloseFeatureModal(); });
            }
            else if (full && PartyHost) Alternate("换搭档", NextPartner);
            else Alternate("复制邀请", ShareParty);
            if (practice) featureModalCaptionText.text = _party.practice.title;
            featureModalBodyText.richText = false;
            featureModalBodyText.text = string.Join("\n", Array.ConvertAll(_party.members, m =>
                (_party.two_vs_two ? (m.team_id == 1 ? "青 " : "朱 ") : "") +
                (m.user_id == _party.host_user_id ? (m.ready ? "房主 " : "等房主 ") : m.ready ? "已准备 " : "未准备 ") +
                (m.user_id == _profile.user_id ? "我" : m.nickname)));
            if (practice) featureModalBodyText.text += "\n挑战码 " + _party.practice.code + "\n" + Describe(_party.practice);
            btnFeatureModalConfirm.GetComponentInChildren<TMP_Text>(true).text = PartyHost ? "开战" : MyReady ? "取消准备" : "准备";
            btnFeatureModalConfirm.interactable = !_partyBusy && _party.status == "waiting" && (!_party.two_vs_two || full) && (!PartyHost || CanStartParty);
        }

        private void ShareParty()
        {
            _platform.ShareFriendRoomInvite(_party.room_code, _party.mode);
        }

        private void NextPartner()
        {
            if (_partyBusy || !PartyHost || _party.members.Length != 4) return;
            int current = Array.FindIndex(_party.members, m => m.user_id != _party.host_user_id && m.team_id == 1);
            // Host occupies the first seat throughout the lifetime of an invite.
            StartCoroutine(PartyAction(_partyGeneration, "partner", _party.members[current % 3 + 1].user_id));
        }

        private void ConfirmModal()
        {
            if (string.IsNullOrEmpty(_party.room_id))
            {
                var action = _featureModalAction;
                CloseFeatureModal();
                action?.Invoke();
            }
            else if (!_partyBusy) StartCoroutine(PartyAction(_partyGeneration, PartyHost ? "start" : "ready"));
        }

        private IEnumerator WatchParty(int generation)
        {
            int failures = 0;
            while (generation == _partyGeneration)
            {
                yield return new WaitForSecondsRealtime(0.85f);
                if (generation != _partyGeneration || _partyBusy) continue;
                PartyResponse response = default;
                int version = _partyRevision;
                yield return networkClient.PostJson<PartyRequest, PartyResponse>("/api/v1/rooms/status",
                    new PartyRequest { room_id = _party.room_id }, (ok, data, _) => { if (ok) response = data; });
                if (generation != _partyGeneration || _partyBusy || version != _partyRevision) continue;
                if (!response.ok && ++failures < 3) continue;
                if (!response.ok || response.room.status == "finished")
                {
                    CloseFeatureModal();
                    SetStatus("房间已关闭、有人退出再战或连接中断");
                    yield break;
                }
                failures = 0;
                _party = response.room;
                if (_party.status == "in_battle") yield return PartyAction(generation, "reconnect");
                else RefreshParty();
            }
        }

        private int _partyRevision;
        private IEnumerator PartyAction(int generation, string route, string partner = null)
        {
            _partyBusy = true;
            _partyRevision++;
            string id = _party.room_id;
            btnFeatureModalConfirm.interactable = false;
            btnFeatureModalCloseX.interactable = false;
            if (route == "ready" || route == "partner")
            {
                yield return networkClient.PostJson<PartyRequest, PartyResponse>("/api/v1/rooms/" + route,
                    new PartyRequest { room_id = id, ready = !MyReady, partner_id = partner, team_revision = _party.team_revision },
                    (ok, data, _) => { if (ok && data.ok && generation == _partyGeneration) _party = data.room; });
            }
            else
            {
                RoomStartRespDto ticket = default;
                yield return networkClient.PostJson<RoomStartReqDto, RoomStartRespDto>("/api/v1/rooms/" + route,
                    new RoomStartReqDto { room_id = id }, (ok, data, _) => { if (ok) ticket = data; });
                if (generation != _partyGeneration) yield break;
                if (ticket.ok && ticket.room_id == id)
                {
                    _activeRoomId = id;
                    _selectedAffix = _party.affix;
                    _playedCode = _party.practice.code;
                    _series = _party.mode == "classic_pvp" && _party.round > 0 ? _party : default;
                    _party = default;
                    CloseFeatureModal();
                    EnterBattleUi();
                    networkClient.ConnectBattle(ticket.battle_ws_url, id, ticket.ticket);
                    yield break;
                }
                SetStatus("开战未确认，正在检查房间");
            }
            if (generation != _partyGeneration) yield break;
            _partyBusy = false;
            btnFeatureModalCloseX.interactable = true;
            RefreshParty();
        }

        private void LeaveParty(string id)
        {
            StartCoroutine(networkClient.PostJson<RoomStartReqDto, PartyResponse>("/api/v1/rooms/leave",
                new RoomStartReqDto { room_id = id }, null));
        }

        private void CloseParty()
        {
            ++_partyGeneration;
            if (!string.IsNullOrEmpty(_party.room_id)) LeaveParty(_party.room_id);
            _party = default;
            _partyBusy = false;
            _codeInput = null;
            if (_numberKeyboard != null) _numberKeyboard.active = false;
            _numberKeyboard = null;
            if (btnFeatureModalConfirm != null) btnFeatureModalConfirm.interactable = true;
            if (btnFeatureModalCloseX != null) btnFeatureModalCloseX.interactable = true;
            if (featureModalBodyText != null) featureModalBodyText.richText = true;
        }
    }
}
