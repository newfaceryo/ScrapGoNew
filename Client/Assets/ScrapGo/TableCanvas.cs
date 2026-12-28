using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace ScrapGo.Client
{
    // A single camera renders the same UI to the player window or a verification texture.
    // All layout and hit-testing coordinates are measured from the top left of a 1440x900 board.
    public sealed partial class MatchTable
    {
        private readonly List<Image> boxes = new List<Image>();
        private readonly List<Text> labels = new List<Text>();
        private readonly Dictionary<int, Sprite> corners = new Dictionary<int, Sprite>();
        private Camera tableCamera;
        private Canvas canvas;
        private RectTransform board;
        private Font face;
        private int boxCount, labelCount, depth, width, height;
        private bool dirty = true, released, wasReady, checking;
        private Vector2 pointer = new Vector2(-1, -1), pressedAt = new Vector2(-1, -1);
        private float scale;

        private void SetUpCanvas()
        {
            tableCamera = gameObject.AddComponent<Camera>();
            tableCamera.clearFlags = CameraClearFlags.SolidColor;
            tableCamera.backgroundColor = Background;
            tableCamera.orthographic = true;
            tableCamera.cullingMask = 1 << 5;
            var layer = new GameObject("Match UI", typeof(RectTransform), typeof(Canvas)) { layer = 5 };
            layer.transform.SetParent(transform, false);
            canvas = layer.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceCamera;
            canvas.worldCamera = tableCamera;
            canvas.planeDistance = 1;
            var container = new GameObject("Board", typeof(RectTransform)) { layer = 5 };
            board = container.GetComponent<RectTransform>();
            board.SetParent(layer.transform, false);
            board.anchorMin = board.anchorMax = board.pivot = new Vector2(.5f, .5f);
            board.sizeDelta = new Vector2(1440, 900);
        }

        private void LateUpdate()
        {
            if (checking || match == null) return;
            Resize(Screen.width, Screen.height);
            if (scale <= 0) return;
            var next = ToBoard(Input.mousePosition);
            if (Input.GetMouseButtonDown(0)) pressedAt = next;
            released = Input.GetMouseButtonUp(0);
            bool ready = Ready;
            if (dirty || released || pointer != next || ready != wasReady)
            {
                pointer = next;
                wasReady = ready;
                DrawBoard();
                released = false;
                if (dirty) DrawBoard();
            }
        }

        private Vector2 ToBoard(Vector2 screen) => new Vector2((screen.x - width / 2f) / scale + 720,
            (height / 2f - screen.y) / scale + 450);

        private void Resize(int w, int h)
        {
            if (w == width && h == height) return;
            width = w;
            height = h;
            scale = Mathf.Min(w / 1440f, h / 900f);
            if (scale > 0) canvas.scaleFactor = scale;
            dirty = true;
        }

        private bool Hit(Rect bounds)
        {
            if (!released || !bounds.Contains(pointer) || !bounds.Contains(pressedAt)) return false;
            released = false;
            dirty = true;
            return true;
        }

        private void DrawBoard()
        {
            dirty = false;
            tip = null;
            boxCount = labelCount = depth = 0;
            Box(0, 0, 1440, 900, Background);
            Header();
            Roster(VisiblePosition.State.A, 36, Mint);
            Roster(VisiblePosition.State.B, 730, Coral);
            if (showingReport) Report();
            else
            {
                Skills();
                Sequence();
                HandRow();
                Controls();
            }
            if (help) Instructions();
#if !UNITY_WEBGL || UNITY_EDITOR
            if (lobby) ShowLobby();
#endif
            for (int i = boxCount; i < boxes.Count; i++) boxes[i].gameObject.SetActive(false);
            for (int i = labelCount; i < labels.Count; i++) labels[i].gameObject.SetActive(false);
        }

        private T Place<T>(List<T> pool, int index, float x, float y, float w, float h, float angle = 0)
            where T : Graphic
        {
            if (index == pool.Count)
            {
                var obj = new GameObject(typeof(T).Name, typeof(RectTransform)) { layer = 5 };
                obj.transform.SetParent(board, false);
                var item = obj.AddComponent<T>();
                item.raycastTarget = false;
                item.rectTransform.anchorMin = item.rectTransform.anchorMax = new Vector2(0, 1);
                pool.Add(item);
            }
            T graphic = pool[index];
            if (!graphic.gameObject.activeSelf) graphic.gameObject.SetActive(true);
            RectTransform rect = graphic.rectTransform;
            if (rect.GetSiblingIndex() != depth) rect.SetSiblingIndex(depth);
            depth++;
            rect.anchoredPosition = new Vector2(x + w * .5f, -y - h * .5f);
            rect.sizeDelta = new Vector2(w, h);
            rect.localRotation = Quaternion.Euler(0, 0, -angle);
            return graphic;
        }

        private Sprite Rounded(int radius)
        {
            if (corners.TryGetValue(radius, out var sprite)) return sprite;
            int sideLength = 2 * radius + 2;
            var pixels = new Texture2D(sideLength, sideLength, TextureFormat.RGBA32, false);
            pixels.wrapMode = TextureWrapMode.Clamp;
            for (int y = 0; y < sideLength; y++)
            for (int x = 0; x < sideLength; x++)
            {
                float dx = Mathf.Max(0, Mathf.Abs(x + .5f - sideLength / 2f) - 1);
                float dy = Mathf.Max(0, Mathf.Abs(y + .5f - sideLength / 2f) - 1);
                float alpha = Mathf.Clamp01(radius + .5f - Mathf.Sqrt(dx * dx + dy * dy));
                pixels.SetPixel(x, y, new Color(1, 1, 1, alpha));
            }
            pixels.Apply(false, true);
            sprite = Sprite.Create(pixels, new Rect(0, 0, sideLength, sideLength), new Vector2(.5f, .5f),
                100, 0, SpriteMeshType.FullRect, Vector4.one * radius);
            corners.Add(radius, sprite);
            return sprite;
        }

        private void Box(float x, float y, float w, float h, Color color, float radius = 0)
        {
            var image = Place(boxes, boxCount++, x, y, w, h);
            image.sprite = radius > 0 ? Rounded((int)radius) : null;
            image.type = radius > 0 ? Image.Type.Sliced : Image.Type.Simple;
            image.color = color;
        }

        private void Slash(float x, float y, float w, float h, float degrees, Color color)
        {
            var image = Place(boxes, boxCount++, x, y, w, h, degrees);
            image.sprite = null;
            image.type = Image.Type.Simple;
            image.color = color;
        }

        private void Label(float x, float y, float w, float h, string text, int size, Color color,
            bool bold = false, TextAnchor align = TextAnchor.MiddleLeft)
        {
            var label = Place(labels, labelCount++, x, y, w, h);
            label.font = face;
            label.fontStyle = bold ? FontStyle.Bold : FontStyle.Normal;
            label.fontSize = size;
            label.color = color;
            label.supportRichText = false;
            label.alignment = align;
            label.resizeTextForBestFit = text.Length > 48;
            label.resizeTextMaxSize = size;
            label.resizeTextMinSize = 13;
            label.horizontalOverflow = HorizontalWrapMode.Wrap;
            label.verticalOverflow = VerticalWrapMode.Truncate;
            label.text = text;
        }
    }
}
