using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using UnityEngine;

namespace Linghu.UI
{
    /// <summary>
    /// Strict top-left pixel-coordinate 1:1 UI placement helper (Xuanming Standard V2 R2/R3).
    /// Places every element at exact [x, y, w, h] with scale = 1.000 from layout.json.
    /// </summary>
    public static class LinghuUiLayout1to1
    {
        [Serializable]
        public sealed class HudGroup
        {
            public string anchor;
            public int[] offset;
            public int[] size;

            public void Place(RectTransform target)
            {
                if (offset == null || offset.Length != 2 || size == null || size.Length != 2 ||
                    size[0] <= 0 || size[1] <= 0 ||
                    (anchor != "top-center" && anchor != "bottom-left" && anchor != "bottom-right"))
                    throw new InvalidDataException("Invalid HUD geometry for " + target.name);
                PlaceEdgeNative(target, anchor, offset[0], offset[1], size[0], size[1]);
            }
        }

        [Serializable]
        public sealed class HudGroups
        {
            public HudGroup topBar;
            public HudGroup calloutBanner;
            public HudGroup dpad;
            public HudGroup actionCluster;
        }

        public sealed class ParsedLayout
        {
            public HudGroups groups;
            public int masterWidth;
            public int masterHeight;
            public string shellFile;
            public readonly Dictionary<string, Rect> rects = new Dictionary<string, Rect>(StringComparer.Ordinal);
            public readonly Dictionary<string, int> staticDiffs = new Dictionary<string, int>(StringComparer.Ordinal);
        }

        public static void PlaceTopLeft(RectTransform rt, float x, float y, float w, float h)
        {
            rt.anchorMin = new Vector2(0f, 1f);
            rt.anchorMax = new Vector2(0f, 1f);
            rt.pivot = new Vector2(0f, 1f);
            rt.anchoredPosition = new Vector2(x, -y);
            rt.sizeDelta = new Vector2(w, h);
            rt.localScale = Vector3.one;
        }

        public static void PlaceTopLeft(RectTransform rt, Rect r) => PlaceTopLeft(rt, r.x, r.y, r.width, r.height);

        public static void PlaceCenteredNative(RectTransform rt, float w, float h)
        {
            rt.anchorMin = new Vector2(0.5f, 0.5f);
            rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            // On the even-sized reference canvas, snap the upper-left edge
            // toward the origin for odd native sizes. Leave freely scaled art alone.
            rt.anchoredPosition = new Vector2(-HalfPixel(w), HalfPixel(h));
            rt.sizeDelta = new Vector2(w, h);
            rt.localScale = Vector3.one;
        }

        private static float HalfPixel(float size) =>
            size == Mathf.Floor(size) && ((int)size & 1) != 0 ? 0.5f : 0f;

        public static void PlaceEdgeNative(RectTransform rt, string anchorKind, float offsetX, float offsetY, float w, float h)
        {
            switch (anchorKind)
            {
                case "top-center":
                    rt.anchorMin = new Vector2(0.5f, 1f);
                    rt.anchorMax = new Vector2(0.5f, 1f);
                    rt.pivot = new Vector2(0.5f, 1f);
                    rt.anchoredPosition = new Vector2(offsetX - HalfPixel(w), -offsetY);
                    break;
                case "bottom-left":
                    rt.anchorMin = new Vector2(0f, 0f);
                    rt.anchorMax = new Vector2(0f, 0f);
                    rt.pivot = new Vector2(0f, 0f);
                    rt.anchoredPosition = new Vector2(offsetX, offsetY);
                    break;
                case "bottom-right":
                    rt.anchorMin = new Vector2(1f, 0f);
                    rt.anchorMax = new Vector2(1f, 0f);
                    rt.pivot = new Vector2(1f, 0f);
                    rt.anchoredPosition = new Vector2(-offsetX, offsetY);
                    break;
                default:
                    PlaceCenteredNative(rt, w, h);
                    return;
            }
            rt.sizeDelta = new Vector2(w, h);
            rt.localScale = Vector3.one;
        }

        /// <summary>Parses a Xuanming-format layout.json without external JSON dependencies.</summary>
        public static ParsedLayout ParseLayoutFile(string fullPath)
        {
            if (!File.Exists(fullPath))
                throw new FileNotFoundException("Missing 1:1 commercial UI layout.json", fullPath);

            string json = File.ReadAllText(fullPath);
            var parsed = new ParsedLayout
            {
                masterWidth = ExtractIntField(json, "masterWidth"),
                masterHeight = ExtractIntField(json, "masterHeight"),
                shellFile = ExtractStringField(json, "shellFile")
            };

            string groupsBlock = ExtractObjectBlock(json, "groups");
            if (!string.IsNullOrEmpty(groupsBlock))
                parsed.groups = JsonUtility.FromJson<HudGroups>("{" + groupsBlock + "}");

            string rectsBlock = ExtractObjectBlock(json, "rects");
            if (!string.IsNullOrEmpty(rectsBlock))
            {
                int pos = 0;
                while (true)
                {
                    int q1 = rectsBlock.IndexOf('"', pos);
                    if (q1 < 0) break;
                    int q2 = rectsBlock.IndexOf('"', q1 + 1);
                    if (q2 < 0) break;
                    string key = rectsBlock.Substring(q1 + 1, q2 - q1 - 1);
                    int arrStart = rectsBlock.IndexOf('[', q2);
                    int arrEnd = arrStart > 0 ? rectsBlock.IndexOf(']', arrStart) : -1;
                    if (arrStart < 0 || arrEnd < 0) break;
                    string[] nums = rectsBlock.Substring(arrStart + 1, arrEnd - arrStart - 1).Split(',');
                    if (nums.Length == 4 &&
                        float.TryParse(nums[0].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out float x) &&
                        float.TryParse(nums[1].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out float y) &&
                        float.TryParse(nums[2].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out float w) &&
                        float.TryParse(nums[3].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out float h))
                    {
                        parsed.rects[key] = new Rect(x, y, w, h);
                    }
                    pos = arrEnd + 1;
                }
            }

            string diffBlock = ExtractObjectBlock(json, "staticLockDiffMax");
            if (!string.IsNullOrEmpty(diffBlock))
            {
                int pos = 0;
                while (true)
                {
                    int q1 = diffBlock.IndexOf('"', pos);
                    if (q1 < 0) break;
                    int q2 = diffBlock.IndexOf('"', q1 + 1);
                    if (q2 < 0) break;
                    string key = diffBlock.Substring(q1 + 1, q2 - q1 - 1);
                    int colon = diffBlock.IndexOf(':', q2);
                    if (colon < 0) break;
                    int end = colon + 1;
                    while (end < diffBlock.Length && (char.IsWhiteSpace(diffBlock[end]) || char.IsDigit(diffBlock[end]) || diffBlock[end] == '-'))
                        end++;
                    string valStr = diffBlock.Substring(colon + 1, end - colon - 1).Trim();
                    if (int.TryParse(valStr, NumberStyles.Integer, CultureInfo.InvariantCulture, out int v))
                        parsed.staticDiffs[key] = v;
                    pos = end;
                }
            }

            return parsed;
        }

        private static int ExtractIntField(string json, string field)
        {
            string token = "\"" + field + "\"";
            int idx = json.IndexOf(token, StringComparison.Ordinal);
            if (idx < 0) return 0;
            int colon = json.IndexOf(':', idx + token.Length);
            if (colon < 0) return 0;
            int end = colon + 1;
            while (end < json.Length && (char.IsWhiteSpace(json[end]) || char.IsDigit(json[end]))) end++;
            return int.TryParse(json.Substring(colon + 1, end - colon - 1).Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int v) ? v : 0;
        }

        private static string ExtractStringField(string json, string field)
        {
            string token = "\"" + field + "\"";
            int idx = json.IndexOf(token, StringComparison.Ordinal);
            if (idx < 0) return "";
            int colon = json.IndexOf(':', idx + token.Length);
            if (colon < 0) return "";
            int q1 = json.IndexOf('"', colon + 1);
            if (q1 < 0) return "";
            int q2 = json.IndexOf('"', q1 + 1);
            return q2 > q1 ? json.Substring(q1 + 1, q2 - q1 - 1) : "";
        }

        private static string ExtractObjectBlock(string json, string field)
        {
            string token = "\"" + field + "\"";
            int idx = json.IndexOf(token, StringComparison.Ordinal);
            if (idx < 0) return "";
            int open = json.IndexOf('{', idx + token.Length);
            if (open < 0) return "";
            int depth = 0;
            for (int i = open; i < json.Length; i++)
            {
                if (json[i] == '{') depth++;
                else if (json[i] == '}')
                {
                    depth--;
                    if (depth == 0) return json.Substring(open + 1, i - open - 1);
                }
            }
            return "";
        }
    }
}
