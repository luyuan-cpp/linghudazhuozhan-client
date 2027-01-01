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
            public bool friend_room, ready;
            public string room_code, room_id, mode, map_id, affix;
        }

#pragma warning disable 0649
        [Serializable] private struct PartyRoom
        {
            public string room_code, room_id, host_user_id, mode, map_id, status, affix;
            public RoomMemberDto[] members;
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
                "建房后把六位码分享给好友。\n全员准备后，由房主开战。\n也可以输入好友发来的房间码。",
                PartyIcon, "创建房间", () => { _inviteMap = _citySelection; PickPartyMap(); });
            Alternate("输入房间码", () => CodeEntry(""));
        }

        private void Alternate(string label, Action action)
        {
            _cycleCity = action;
            btnFeatureModalCancel.GetComponentInChildren<TMP_Text>(true).text = label;
        }

        private void PickPartyMap()
        {
            bool coop = _inviteMap == ClassicCities.Length;
            string id = coop ? "exploration" : ClassicCities[_inviteMap];
            var city = CityCatalog.Find(remoteLoader.cityCatalogJson, id);
            string mode = coop ? "coop_expedition" : "classic_pvp";
            OpenFeatureModal("创建房间", coop ? "合作探险" : "经典竞技", city.city_name,
                city.city_name + "\n先备好地图，再邀请好友。\n房间码有效期 15 分钟。", PartyIcon, "确认建房", () =>
                {
                    if (!coop) _citySelection = _inviteMap;
                    PrepareParty(new PartyRequest { friend_room = true, mode = mode, map_id = MapId(mode),
                        affix = coop ? "treasure_drop" : "chain_fire" });
                });
            Alternate("切换地图", () => { _inviteMap = (_inviteMap + 1) % (ClassicCities.Length + 1); PickPartyMap(); });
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
            Alternate("复制邀请", () =>
            {
                _platform.ShareFriendRoomInvite(_party.room_code, _party.mode);
                featureModalCaptionText.text = "邀请码 " + _party.room_code;
            });
            RefreshParty();
            StartCoroutine(WatchParty(_partyGeneration));
        }

        private bool PartyHost => _party.host_user_id == _profile.user_id;
        private bool CanStartParty => _party.members.Length >= 2 && Array.TrueForAll(_party.members, m => m.ready);
        private bool MyReady => Array.Exists(_party.members, m => m.user_id == _profile.user_id && m.ready);

        private void RefreshParty()
        {
            featureModalSubtitleText.text = $"房间码  {_party.room_code}    ·    {_party.members.Length}/4    ·    关闭即退出";
            featureModalCaptionText.text = PartyHost ? "我是房主" : "等待房主开战";
            featureModalBodyText.richText = false;
            featureModalBodyText.text = string.Join("\n", Array.ConvertAll(_party.members, m =>
                (m.user_id == _party.host_user_id ? "房主 " : m.ready ? "已准备 " : "未准备 ") +
                (m.user_id == _profile.user_id ? "我" : m.nickname)));
            btnFeatureModalConfirm.GetComponentInChildren<TMP_Text>(true).text = PartyHost ? "开战" : MyReady ? "取消准备" : "准备";
            btnFeatureModalConfirm.interactable = !_partyBusy && _party.status == "waiting" && (!PartyHost || CanStartParty);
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
        private IEnumerator PartyAction(int generation, string route)
        {
            _partyBusy = true;
            _partyRevision++;
            string id = _party.room_id;
            btnFeatureModalConfirm.interactable = false;
            btnFeatureModalCloseX.interactable = false;
            if (route == "ready")
            {
                yield return networkClient.PostJson<PartyRequest, PartyResponse>("/api/v1/rooms/ready",
                    new PartyRequest { room_id = id, ready = !MyReady },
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
