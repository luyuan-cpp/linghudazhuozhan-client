using System;
using System.Collections;
using System.Collections.Generic;
using Linghu.Network;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Linghu.Gameplay
{
    public sealed partial class LinghuGameApp
    {
        private WorkshopPuzzleDto _draft;
        private bool _editing, _trial, _trialWon;
        private Button _editorExtra;
        private int _brush, _cursorX, _cursorY;
        private readonly Stack<WorkshopPuzzleDto> _undo = new Stack<WorkshopPuzzleDto>();
        private readonly string[] _brushNames = { "木箱", "石墙", "擦除" };

        // Reuse the caption slot in the approved workshop modal.
        private void EditorExtra(string label, Action action)
        {
            var caption = featureModalCaptionText.rectTransform;
            if (_editorExtra == null)
            {
                _editorExtra = Instantiate(btnFeatureModalCancel, caption.parent);
                var rt = (RectTransform)_editorExtra.transform;
                rt.name = "WorkshopAction";
                rt.anchorMin = caption.anchorMin;
                rt.anchorMax = caption.anchorMax;
                rt.pivot = caption.pivot;
                rt.anchoredPosition = caption.anchoredPosition;
                rt.sizeDelta = caption.sizeDelta;
            }
            _editorExtra.onClick = new Button.ButtonClickedEvent();
            _editorExtra.onClick.AddListener(() => { CloseFeatureModal(); action(); });
            _editorExtra.GetComponentInChildren<TMP_Text>(true).text = label;
            _editorExtra.gameObject.SetActive(true);
        }

        private int EditorBusy()
        {
            OpenFeatureModal("我的残局", "正在同步草稿与发布状态", "残局工坊", "请稍候…", PartyIcon, "同步中", null);
            Alternate("取消", CloseFeatureModal);
            btnFeatureModalConfirm.interactable = false;
            return ++_partyGeneration;
        }

        private void MyPuzzles() => StartCoroutine(ReadPuzzles(EditorBusy(), false));

        private IEnumerator ReadPuzzles(int generation, bool proof)
        {
            if (_loggingIn) yield return new WaitUntil(() => !_loggingIn);
            if (string.IsNullOrEmpty(networkClient.AuthToken)) yield return LoginAsync();
            for (int attempt = 0; attempt < (proof ? 6 : 1); ++attempt)
            {
                if (generation != _partyGeneration) yield break;
                WorkshopListRespDto result = default;
                yield return networkClient.PostJson<WorkshopPlayReqDto, WorkshopListRespDto>("/api/v1/workshop/mine",
                    default, (ok, data, _) => { if (ok) result = data; });
                if (generation != _partyGeneration) yield break;
                if (!result.ok) break;
                var list = result.puzzles ?? Array.Empty<WorkshopPuzzleDto>();
                if (!proof)
                {
                    CloseFeatureModal();
                    BrowseMine(list, 0);
                    yield break;
                }
                int index = Array.FindIndex(list, p => p.puzzle_id == _draft.puzzle_id && p.spec_revision == _draft.spec_revision);
                if (index < 0) break;
                if (!string.IsNullOrEmpty(list[index].challenge_code))
                {
                    CloseFeatureModal();
                    Published(list[index]);
                    yield break;
                }
                yield return new WaitForSecondsRealtime(.65f);
            }
            if (generation != _partyGeneration) yield break;
            CloseFeatureModal();
            OpenFeatureModal("我的残局", "暂未确认发布状态", "重新查询", "请稍后检查我的残局，确认版本与挑战码。", PartyIcon, "我的残局", MyPuzzles);
        }

        private void Published(WorkshopPuzzleDto p)
        {
            OpenFeatureModal("已发布", $"挑战码  {p.challenge_code}    ·    第 {p.spec_revision} 版", "好友挑战",
                $"限用 {p.bubble_limit} 泡破掉 {p.crates.Length} 个木箱。\n好友可在好友开黑页输入六位码。\n再次保存修改会让旧码失效。",
                PartyIcon, "分享挑战", () =>
                {
                    _platform.ShareFriendRoomInvite(p.challenge_code, "workshop_puzzle");
                    Published(p);
                    featureModalBodyText.text = $"可将挑战码 {p.challenge_code} 发给好友。\n好友开黑  ·  输入房间码  ·  开始破阵";
                });
            Alternate("我的残局", MyPuzzles);
            EditorExtra("重新编辑", () => EditPuzzle(p));
        }

        private void BrowseMine(WorkshopPuzzleDto[] list, int i)
        {
            if (list.Length == 0)
            {
                OpenFeatureModal("我的残局", "先试玩，通关自动发布", "逐格编辑",
                    "点格子摆木箱或石墙，再点一次移除。\n左上角是起点。限泡数可调为 1 到 20。\n可存草稿，通关后获得六位挑战码。",
                    PartyIcon, "新建残局", NewPuzzle);
                Alternate("返回工坊", WorkshopHome);
                return;
            }
            var p = list[i];
            bool live = !string.IsNullOrEmpty(p.challenge_code);
            OpenFeatureModal("我的残局", $"第 {i+1} / {list.Length} 题    ·    第 {p.spec_revision} 版    ·    " +
                (live ? "挑战码 " + p.challenge_code : "草稿"), "",
                $"木箱 {p.crates.Length}    石墙 {p.walls?.Length ?? 0}    限用 {p.bubble_limit} 泡\n" +
                (live ? "已发布，可分享给好友或重新编辑。" : "继续编辑，试玩通关即可发布。"),
                PartyIcon, live ? "查看分享" : "继续编辑", () => { if (live) Published(p); else EditPuzzle(p); });
            Alternate("下一题", () => BrowseMine(list, (i+1)%list.Length));
            if (list.Length < 10) EditorExtra("新建残局", NewPuzzle);
        }

        private void NewPuzzle() => EditPuzzle(new WorkshopPuzzleDto { title = "道友残局", bubble_limit = 3,
            crates = Array.Empty<GridCoordDto>(), walls = Array.Empty<GridCoordDto>() });

        private void EditPuzzle(WorkshopPuzzleDto p)
        {
            _citySelection = 0;
            if (AwaitCity("workshop_puzzle", () => EditPuzzle(p))) return;
            CloseFeatureModal();
            _draft = p;
            _undo.Clear();
            _cursorX = _cursorY = _brush = 0;
            _editing = true;
            lobbyPanel.SetActive(false);
            battleHudPanel.SetActive(true);
            if (UnityEngine.EventSystems.EventSystem.current != null)
                UnityEngine.EventSystems.EventSystem.current.SetSelectedGameObject(null);
            Label(btnBackToLobby, "退出编辑");
            Label(btnPlaceBubble, "完成");
            Label(btnPushBox, "撤销");
            DrawDraft();
        }

        private static void Label(Button b, string s) => b.GetComponentInChildren<TMP_Text>(true).text = s;

        private void ReadEditor()
        {
            if (!UnityEngine.Input.GetMouseButtonDown(0)) return;
            Vector3 world = arenaView.arenaCamera.ScreenToWorldPoint(UnityEngine.Input.mousePosition);
            Paint(Mathf.FloorToInt(world.x), Mathf.FloorToInt(LinghuBattleArenaView.GridH - world.y));
        }

        private void MoveBrush(string dir)
        {
            if (string.IsNullOrEmpty(dir)) return;
            _cursorX = Mathf.Clamp(_cursorX + (dir == "E" ? 1 : dir == "W" ? -1 : 0), 1, 13);
            _cursorY = Mathf.Clamp(_cursorY + (dir == "S" ? 1 : dir == "N" ? -1 : 0), 1, 11);
            DrawDraft();
        }

        private void Paint(int x, int y)
        {
            if (x < 1 || x > 13 || y < 1 || y > 11) return;
            if (x == 1 && y == 1) { ShowCallout("起点需要留空"); return; }
            var cell = new GridCoordDto { x = x, y = y };
            var crates = new List<GridCoordDto>(_draft.crates);
            var walls = new List<GridCoordDto>(_draft.walls ?? Array.Empty<GridCoordDto>());
            bool box = crates.Remove(cell), wall = walls.Remove(cell);
            if (_brush == 2 && !box && !wall) return;
            if (_brush == 0 && !box) crates.Add(cell);
            if (_brush == 1 && !wall) walls.Add(cell);
            if (crates.Count > 40 || walls.Count > 40) { ShowCallout("木箱与石墙各最多 40 个"); return; }
            _undo.Push(_draft);
            _draft.crates = crates.ToArray();
            _draft.walls = walls.ToArray();
            _cursorX = _cursorY = 0;
            DrawDraft();
        }

        private void DrawDraft()
        {
            Label(btnKickBubble, _brushNames[_brush]);
            Label(btnUseNeedle, "限泡 " + _draft.bubble_limit);
            battleHudText.text = $"点格摆放 · 同格移除    木箱 {_draft.crates.Length}/40    石墙 {_draft.walls?.Length ?? 0}/40    限泡 {_draft.bubble_limit}";
            arenaView.RenderSnapshot(new BattleSnapshotDto {
                mode = "workshop_puzzle", phase = "editing", walls = _draft.walls,
                players = new[] { new BattlePlayerDto { user_id = "spawn", hero_id = _heroes[_heroIndex], team_id = 1,
                    x = 1.5f, y = 1.5f, state = "alive", connected = true, facing = "S" } },
                crates = Array.ConvertAll(_draft.crates, c => new BattleCrateDto { grid_x = c.x, grid_y = c.y }),
                pickups = _cursorX == 0 ? null : new[] { new BattlePickupDto { grid_x = _cursorX, grid_y = _cursorY, kind = "power" } }
            });
        }

        private void FinishEdit(bool exit)
        {
            if (!exit && _draft.crates.Length == 0) { ShowCallout("请先摆放一个木箱"); return; }
            _editing = false;
            Label(btnKickBubble, "踢泡");
            Label(btnPushBox, "推箱");
            Label(btnPlaceBubble, "放泡");
            Label(btnUseNeedle, "铜针自救");
            Label(btnBackToLobby, "返回大厅");
            ShowLobby();
            if (exit)
            {
                OpenFeatureModal("退出编辑", "本次未保存的修改将丢失", "", "已保存的版本不受影响。", PartyIcon, "继续编辑", ResumeEditing);
                Alternate("放弃修改", CloseFeatureModal);
                return;
            }
            bool unchanged = _undo.Count == 0 && !string.IsNullOrEmpty(_draft.puzzle_id);
            if (unchanged && !string.IsNullOrEmpty(_draft.challenge_code)) { Published(_draft); return; }
            OpenFeatureModal("试玩发布", $"木箱 {_draft.crates.Length}    ·    限用 {_draft.bubble_limit} 泡", "",
                "试玩将先保存草稿。通关后自动发布。\n未通关可以继续修改，再次尝试。" +
                (_draft.status == "published" ? "\n保存后，之前分享的挑战码将失效。" : ""),
                PartyIcon, "试玩发布", () => SubmitDraft(true, unchanged));
            Alternate("只存草稿", () => SubmitDraft(false, unchanged));
            EditorExtra("继续编辑", () => ResumeEditing());
        }

        private void ResumeEditing()
        {
            var undo = _undo.ToArray();
            EditPuzzle(_draft);
            for (int i = undo.Length-1; i >= 0; --i) _undo.Push(undo[i]);
        }

        private void SubmitDraft(bool play, bool unchanged) => StartCoroutine(SavePuzzle(EditorBusy(), play, unchanged));

        private IEnumerator SavePuzzle(int generation, bool play, bool unchanged)
        {
            if (!unchanged)
            {
                WorkshopSaveRespDto saved = default;
                var req = new WorkshopSaveReqDto { puzzle_id = _draft.puzzle_id, title = _draft.title,
                    tile_theme = _draft.tile_theme, hint = _draft.hint, spec_revision = _draft.spec_revision,
                    crates = _draft.crates, walls = _draft.walls, bubble_limit = _draft.bubble_limit };
                yield return networkClient.PostJson<WorkshopSaveReqDto, WorkshopSaveRespDto>("/api/v1/workshop/save", req,
                    (ok, data, _) => { if (ok) saved = data; });
                if (generation != _partyGeneration) yield break;
                if (!saved.ok)
                {
                    CloseFeatureModal();
                    OpenFeatureModal("未保存", "请检查网络或版本变化", "", "最多保留 10 道题。可继续编辑或重新读取。", PartyIcon, "继续编辑", ResumeEditing);
                    Alternate("重新读取", MyPuzzles);
                    yield break;
                }
                _draft = saved.puzzle;
                _undo.Clear();
            }
            if (!play)
            {
                CloseFeatureModal();
                OpenFeatureModal("草稿已保存", $"第 {_draft.spec_revision} 版", "仅自己可见", "现在试玩，清空木箱后自动发布。", PartyIcon, "试玩发布", () => SubmitDraft(true, true));
                Alternate("继续编辑", () => EditPuzzle(_draft));
                yield break;
            }
            WorkshopPlayRespDto ticket = default;
            yield return networkClient.PostJson<WorkshopPlayReqDto, WorkshopPlayRespDto>("/api/v1/workshop/play",
                new WorkshopPlayReqDto { puzzle_id = _draft.puzzle_id, spec_revision = _draft.spec_revision, is_author_verify = true },
                (ok, data, _) => { if (ok) ticket = data; });
            if (generation != _partyGeneration) yield break;
            CloseFeatureModal();
            if (!ticket.ok || !ticket.is_author_verify || ticket.puzzle_id != _draft.puzzle_id) { MyPuzzles(); yield break; }
            _trial = true;
            _trialWon = false;
            _activeRoomId = ticket.room_id;
            EnterBattleUi();
            networkClient.ConnectBattle(ticket.battle_ws_url, ticket.room_id, ticket.ticket);
        }

        private void ExitPuzzleOrMatch()
        {
            if (_editing) { FinishEdit(true); return; }
            bool trial = _trial;
            _trial = false;
            ReturnToLobby();
            if (!trial) return;
            Label(btnSettlementClose, "返回灵葫堂");
            if (_trialWon) StartCoroutine(ReadPuzzles(EditorBusy(), true));
            else EditPuzzle(_draft);
        }
    }
}
