using System;
using System.Collections;
using System.Text.RegularExpressions;
using Linghu.Art;
using Linghu.Network;
using TMPro;
using UnityEngine;

namespace Linghu.Gameplay
{
    public sealed partial class LinghuGameApp
    {
        private const string PartyIcon = "ui/spring-mode-badges-v1/classic.png";
        [Serializable] private struct PartyRequest
        {
            public bool friend_room, ready, two_vs_two;
            public string partner_id;
            public int team_revision;
            public string room_code, room_id, mode, map_id, affix;
        }

#pragma warning disable 0649
        [Serializable] private struct PartyRoom
        {
            public string room_code, room_id, host_user_id, mode, map_id, status, affix;
            public RoomMemberDto[] members;
            public bool two_vs_two;
            public int team_revision;
        }
        [Serializable] private struct PartyResponse { public bool ok; public PartyRoom room; }
#pragma warning restore 0649

        private PartyRoom _party;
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
                "切换模式可选 2v2 组队。\n全员准备后，由房主开战。\n也可以输入好友发来的房间码。",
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
            OpenFeatureModal("加入房间", "输入好友分享的六位房间码", "好友邀请", "", PartyIcon, "加入房间", null);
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
            featureModalBodyText.text = "房间码\n" + code.PadRight(6, '_') + "\n确认后检查地图资源";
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
            yield return networkClient.PostJson<PartyRequest, PartyResponse>("/api/v1/rooms/" + route, request,
                (ok, data, _) => { if (ok) response = data; });
            if (generation != _partyGeneration)
            {
                if (response.ok && route != "lookup") LeaveParty(response.room.room_id);
                yield break;
            }
            CloseFeatureModal();
            if (!response.ok)
            {
                SetStatus("房间已满、房间码无效或连接失败，请重试");
                yield break;
            }
            if (route == "lookup")
            {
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
            StartCoroutine(WatchParty(_partyGeneration));
        }

        private bool PartyHost => _party.host_user_id == _profile.user_id;
        private bool CanStartParty => _party.members.Length >= (_party.two_vs_two ? 4 : 2) && Array.TrueForAll(_party.members, m => m.ready);
        private bool MyReady => Array.Exists(_party.members, m => m.user_id == _profile.user_id && m.ready);

        private void RefreshParty()
        {
            featureModalSubtitleText.text = $"房间码  {_party.room_code}    ·    {_party.members.Length}/4    ·    关闭即退出";
            bool full = _party.two_vs_two && _party.members.Length == 4;
            featureModalCaptionText.text = _party.two_vs_two ? (full ? "2v2 · 换队需重新准备" : "2v2 · 等待满员")
                : PartyHost ? "我是房主" : "等待房主开战";
            if (full && PartyHost) Alternate("换搭档", NextPartner);
            else Alternate("复制邀请", ShareParty);
            featureModalBodyText.richText = false;
            featureModalBodyText.text = string.Join("\n", Array.ConvertAll(_party.members, m =>
                (_party.two_vs_two ? (m.team_id == 1 ? "青 " : "朱 ") : "") +
                (m.user_id == _party.host_user_id ? "房主 " : m.ready ? "已准备 " : "未准备 ") +
                (m.user_id == _profile.user_id ? "我" : m.nickname)));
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
                    SetStatus("房间已关闭或连接中断");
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
