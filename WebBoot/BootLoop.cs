using System.Runtime.InteropServices;
using Linghu.Gameplay;
using UnityEngine;

// This player shares the exact Unity offline simulation with the full client.
// The browser owns the approved 2D shell and reports input as a single bit mask.
public sealed class BootLoop : MonoBehaviour
{
    [DllImport("__Internal")] private static extern int TownInput();
    [DllImport("__Internal")] private static extern void TownRender(string snapshot, string sound);

    private readonly LinghuLocalSandbox game = new LinghuLocalSandbox();
    private static readonly string[] Heroes = { "guan_yu", "lin_chong", "sun_wukong", "zhao_yun" };
    private static readonly string[] Skins = { "", "1189", "1445" };
    private static readonly string[] Directions = { "", "N", "S", "W", "E", "", "", "" };
    private float elapsed;

    private void Awake() => Application.targetFrameRate = 60;

    private void Update()
    {
        int input = TownInput();
        if ((input & 256) != 0) { game.Stop(); return; }
        if ((input & 512) != 0)
        {
            string mode = (input & 1024) != 0 ? "coop_expedition" : (input & 32768) != 0 ? "box_push" : "classic_pvp";
            game.MapId = mode == "coop_expedition" ? "exploration" :
                (input & 65536) != 0 ? "desert" : (input & 131072) != 0 ? "pig" : "spring_town_01";
            game.Start(Heroes[(input >> 11) & 3], Skins[((input >> 13) & 3) % 3], mode,
                "resonance_spring_wealth_hall", "normal");
            elapsed = .05f;
        }
        if (!game.IsActive) return;
        game.SetMove(Directions[input & 7]);
        if ((input & 8) != 0) game.PlaceBubble();
        if ((input & 16) != 0) game.KickBubble();
        if ((input & 32) != 0) game.PushBox();
        if ((input & 64) != 0) game.UseNeedle();
        if ((input & 128) != 0) game.TriggerSwitch();
        elapsed += Mathf.Min(Time.deltaTime, .1f);
        while (elapsed >= .05f)
        {
            elapsed -= .05f;
            var snapshot = game.Step(.05f);
            TownRender(JsonUtility.ToJson(snapshot), game.LastSfxEvent);
            if (snapshot.phase == "finished") { game.Stop(); break; }
        }
    }
}
