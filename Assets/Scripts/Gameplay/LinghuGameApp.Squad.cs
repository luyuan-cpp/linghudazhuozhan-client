using Linghu.Network;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Linghu.Gameplay
{
    public sealed partial class LinghuGameApp
    {
        private Button _squadButton;
        private TMP_Text _squadLabel;
        private string _squadCommand, _squadHint, _squadHud, _squadResult;

        private void HideSquad()
        {
            _squadCommand = _squadHint = _squadHud = _squadResult = null;
            if (_squadButton != null) _squadButton.gameObject.SetActive(false);
        }

        private void SendSquad()
        {
            if (_squadCommand != null) networkClient?.SendBattleCommand(_squadCommand);
        }

        private void ReadSquadInput()
        {
            if (_squadCommand == null) return;
            if (UnityEngine.Input.GetKeyDown(_squadCommand == "rescue" ? KeyCode.R : KeyCode.T)
                || UnityEngine.Input.GetKeyDown(KeyCode.JoystickButton4)) SendSquad();
        }

        private void SquadStep(BattleSnapshotDto snap)
        {
            if (_sandbox.IsActive || snap.mode != "classic_pvp" || snap.players?.Length != 4)
            {
                HideSquad();
                return;
            }
            BattlePlayerDto me = default, ally = default;
            foreach (var p in snap.players) if (p.user_id == _profile.user_id) me = p;
            foreach (var p in snap.players) if (p.user_id != me.user_id && p.team_id == me.team_id) ally = p;
            if (string.IsNullOrEmpty(ally.user_id)) { HideSquad(); return; }
            string team = me.team_id == 1 ? "青队 · 单星" : "朱队 · 双星";
            if (snap.phase == "finished")
            {
                HideSquad();
                _squadHud = $"2v2 · {team} · 对局结束";
                _squadResult = $"\n{team}  救援 {me.rescues + ally.rescues} 次" + (me.combo_used ? " · 双葫开阵" : "");
                return;
            }
            if (_squadButton == null)
            {
                _squadButton = Instantiate(btnBackToLobby, btnBackToLobby.transform.parent);
                _squadButton.name = "SquadAction";
                ((RectTransform)_squadButton.transform).anchoredPosition += new Vector2(0, -210);
                _squadLabel = _squadButton.GetComponentInChildren<TMP_Text>(true);
                _squadLabel.enableAutoSizing = false;
                _squadLabel.fontSize = 24;
                _squadLabel.overflowMode = TextOverflowModes.Overflow;
                _squadButton.onClick = new Button.ButtonClickedEvent();
                _squadButton.onClick.AddListener(SendSquad);
            }
            _squadButton.gameObject.SetActive(true);
            _squadCommand = _squadHint = null;
            string label;
            if (me.state != "alive") label = me.state == "trapped" ? "等待救援" : "观战中";
            else if (ally.state == "dead") label = "队友出局";
            else if (!ally.connected) label = "队友掉线";
            else if (ally.state == "trapped")
            {
                if (me.needles > 0) _squadCommand = "rescue";
                label = (me.needles > 0 ? "飞针 R " : "靠近救援 ") + $"{ally.trapped_sec:F1}s";
                _squadHint = me.needles > 0 ? "消耗一根针，立即救出队友" : "走到队友身边即可救援";
            }
            else if (me.combo_used) label = me.shield_ticks > 0 ? $"护盾 {me.shield_ticks / 20f:F1}s" : "已合体";
            else if (me.combo_ticks > 0) label = $"等接招 {me.combo_ticks / 20f:F1}s";
            else if (me.combo_ready)
            {
                _squadCommand = "combo";
                label = ally.combo_ticks > 0 ? $"接招 T {ally.combo_ticks / 20f:F1}s" : "发起合体 T";
                if (ally.combo_ticks > 0) _squadHint = "队友邀你开阵！点击接招";
            }
            else label = $"合体 {Mathf.Max(0, 8 - snap.tick / 20)}s";
            _squadLabel.text = label;
            if (_squadHint != null && calloutBanner != null && calloutText != null)
            {
                calloutText.text = _squadHint;
                calloutBanner.SetActive(true);
                _calloutTimer = 0.25f;
            }
            _squadButton.interactable = _squadCommand != null;
            _squadHud = $"2v2 · {team} · 剩余 {snap.remaining_sec:F1}s · 针 {me.needles} · 救援 {me.rescues}";
        }
    }
}
