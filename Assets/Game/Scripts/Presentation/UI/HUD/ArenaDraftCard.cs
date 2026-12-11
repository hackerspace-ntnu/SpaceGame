using System;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace SpaceGame.Presentation
{
    /// <summary>
    /// How the draft's cards look and move. One instance on <see cref="ArenaDraftUI"/>, shared by its
    /// three cards, so the whole look is tuned in one Inspector.
    /// </summary>
    [Serializable]
    public class ArenaDraftCardStyle
    {
        public Vector2 size = new(270f, 420f);

        [Header("Colours")]
        public Color frame = new(0.62f, 0.52f, 0.33f, 1f);
        public Color frameHovered = new(0.95f, 0.82f, 0.52f, 1f);
        public Color panel = new(0.035f, 0.055f, 0.09f, 1f);
        public Color art = new(0.06f, 0.10f, 0.18f, 1f);
        public Color artGlow = new(0.30f, 0.55f, 0.95f, 0.55f);
        public Color name = new(0.96f, 0.92f, 0.82f, 1f);
        public Color replaces = new(0.988f, 0.686f, 0.251f, 0.92f);

        [Header("Layout")]
        [Tooltip("Height of the text block under the art: emblem, name and blurb.")]
        public float textHeight = 140f;
        public float iconSize = 200f;

        [Header("Motion")]
        [Tooltip("Pixels a card rises while the pointer is over it.")]
        public float hoverLift = 16f;
        [Tooltip("Scale a card grows to while the pointer is over it.")]
        public float hoverScale = 1.05f;
        public float hoverSpeed = 14f;
        [Tooltip("Pixels a card rises from as it is dealt.")]
        public float dealRise = 70f;
        public float dealSeconds = 0.35f;
        [Tooltip("Seconds between one card being dealt and the next.")]
        public float dealStagger = 0.09f;
        [Tooltip("Opacity of the cards not picked, once a pick is made.")]
        [Range(0f, 1f)] public float passedAlpha = 0.35f;
    }

    /// <summary>
    /// One card of the arena's artifact draft: a tall framed card with the artifact's icon over a
    /// glow, a diamond, its name and a line saying what it does. It rises and brightens under the
    /// pointer, is dealt in with a short rise and fade, and once a pick is made it either shows
    /// <c>LOCKED IN</c> or fades back with the cards that were passed over.
    ///
    /// <para>
    /// The root is the hit area and never moves; only its <c>Body</c> child lifts and scales, so a
    /// card rising under the pointer cannot rise out from under it and flicker.
    /// </para>
    /// </summary>
    public class ArenaDraftCard : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler, IPointerClickHandler
    {
        public event Action Clicked;

        private ArenaDraftCardStyle style;
        private RectTransform body;
        private CanvasGroup group;
        private Image glow;
        private Image frame;
        private Image icon;
        private TextMeshProUGUI nameLabel;
        private TextMeshProUGUI blurbLabel;
        private RectTransform replacesRibbon;
        private TextMeshProUGUI replacesLabel;
        private RectTransform lockedStamp;

        private bool hovered;
        private bool interactable;
        private bool chosen;
        private bool passed;
        private float hover;
        private float dealtAt = float.NegativeInfinity;

        public static ArenaDraftCard Build(RectTransform parent, string name, ArenaDraftCardStyle style)
        {
            RectTransform root = UIBuilder.Rect(name, parent);
            root.sizeDelta = style.size;
            UIBuilder.HitArea(root);

            ArenaDraftCard card = root.gameObject.AddComponent<ArenaDraftCard>();
            card.style = style;
            card.group = root.gameObject.AddComponent<CanvasGroup>();
            card.Compose(root);
            return card;
        }

        /// <summary>
        /// What the card shows. <paramref name="replaces"/> names the drafted artifact taking it would
        /// push out, or is empty while there is room.
        /// </summary>
        public void Show(Sprite art, string title, string blurb, string replaces)
        {
            icon.sprite = art;
            icon.enabled = art != null;
            nameLabel.text = title.ToUpperInvariant();
            blurbLabel.text = blurb;

            bool replacing = !string.IsNullOrEmpty(replaces);
            replacesRibbon.gameObject.SetActive(replacing);
            if (replacing) replacesLabel.text = $"REPLACES {replaces.ToUpperInvariant()}";
        }

        /// <summary>Starts the card's deal-in from now, <paramref name="delay"/> seconds late.</summary>
        public void Deal(float delay) => dealtAt = Time.unscaledTime + delay;

        /// <summary>Whether it can be picked, whether it is the one picked, and whether it was passed over.</summary>
        public void SetLook(bool canPick, bool isChosen, bool isPassed)
        {
            interactable = canPick;
            chosen = isChosen;
            passed = isPassed;
            lockedStamp.gameObject.SetActive(isChosen);
        }

        public void OnPointerEnter(PointerEventData eventData) => hovered = true;

        public void OnPointerExit(PointerEventData eventData) => hovered = false;

        public void OnPointerClick(PointerEventData eventData)
        {
            if (interactable && eventData.button == PointerEventData.InputButton.Left) Clicked?.Invoke();
        }

        private void OnDisable() => hovered = false;

        private void Update()
        {
            // Unscaled, like every other overlay: nothing here should stall if the clock is frozen.
            float raised = chosen || (hovered && interactable) ? 1f : 0f;
            hover = Mathf.Lerp(hover, raised, 1f - Mathf.Exp(-style.hoverSpeed * Time.unscaledDeltaTime));

            float dealt = style.dealSeconds > 0f
                ? Mathf.Clamp01((Time.unscaledTime - dealtAt) / style.dealSeconds)
                : 1f;
            float settle = 1f - (1f - dealt) * (1f - dealt);

            body.anchoredPosition = new Vector2(0f, hover * style.hoverLift - (1f - settle) * style.dealRise);
            body.localScale = Vector3.one * Mathf.Lerp(1f, style.hoverScale, hover);

            group.alpha = settle * (passed ? style.passedAlpha : 1f);

            frame.color = Color.Lerp(style.frame, style.frameHovered, hover);
            Color halo = style.frameHovered;
            halo.a *= hover * 0.6f;
            glow.color = halo;
        }

        // ───────────────────────────────────────────────────────────────── build

        private void Compose(RectTransform root)
        {
            body = UIBuilder.Rect("Body", root);
            body.anchorMin = body.anchorMax = new Vector2(0.5f, 0.5f);
            body.pivot = new Vector2(0.5f, 0.5f);
            body.sizeDelta = style.size;

            RectTransform glowRect = Centred("Glow", body, Vector2.zero, style.size + new Vector2(160f, 160f));
            glow = UIBuilder.Sprite(glowRect, UITheme.GlowSprite, Color.clear, Image.Type.Simple);

            frame = UIBuilder.Sprite(UIBuilder.Fill(UIBuilder.Rect("Frame", body)), UITheme.ChipSprite, style.frame);
            UIBuilder.Sprite(UIBuilder.Fill(UIBuilder.Rect("Panel", body), 3f, 3f, 3f, 3f), UITheme.ChipSprite, style.panel);

            RectTransform art = UIBuilder.Fill(UIBuilder.Rect("Art", body), 12f, style.textHeight, 12f, 12f);
            UIBuilder.Sprite(art, UITheme.ChipSprite, style.art);
            UIBuilder.Sprite(Centred("ArtGlow", art, Vector2.zero, Vector2.one * style.iconSize * 1.45f),
                             UITheme.GlowSprite, style.artGlow, Image.Type.Simple);

            icon = UIBuilder.Sprite(Centred("Icon", art, Vector2.zero, Vector2.one * style.iconSize),
                                    null, Color.white, Image.Type.Simple);
            icon.preserveAspect = true;

            BuildReplaces(art);
            BuildLocked(art);

            // The inner hairline, inside the frame: the second border that makes it read as a card.
            Color hairline = style.frame;
            hairline.a = 0.4f;
            UIBuilder.Sprite(UIBuilder.Fill(UIBuilder.Rect("Hairline", body), 8f, 8f, 8f, 8f), UITheme.OutlineSprite, hairline);

            BuildEmblem();

            // Name and blurb hang off the card's bottom edge, inside the text block under the art.
            RectTransform nameRect = UIBuilder.Rect("Name", body);
            nameRect.anchorMin = new Vector2(0f, 0f);
            nameRect.anchorMax = new Vector2(1f, 0f);
            nameRect.offsetMin = new Vector2(16f, style.textHeight - 56f);
            nameRect.offsetMax = new Vector2(-16f, style.textHeight - 18f);
            nameLabel = UIBuilder.Label(nameRect, string.Empty, UITheme.LabelSize + 2, style.name,
                                        TextAlignmentOptions.Center, FontStyles.Bold);
            nameLabel.characterSpacing = 4f;

            RectTransform blurbRect = UIBuilder.Rect("Blurb", body);
            blurbRect.anchorMin = new Vector2(0f, 0f);
            blurbRect.anchorMax = new Vector2(1f, 0f);
            blurbRect.offsetMin = new Vector2(20f, 14f);
            blurbRect.offsetMax = new Vector2(-20f, style.textHeight - 58f);
            blurbLabel = UIBuilder.Label(blurbRect, string.Empty, UITheme.CaptionSize, UITheme.Muted,
                                         TextAlignmentOptions.Top);
            blurbLabel.textWrappingMode = TextWrappingModes.Normal;
            blurbLabel.overflowMode = TextOverflowModes.Truncate;
        }

        /// <summary>The small diamond where the art meets the text, like a gem set into the frame.</summary>
        private void BuildEmblem()
        {
            RectTransform outer = UIBuilder.Rect("Emblem", body);
            outer.anchorMin = outer.anchorMax = new Vector2(0.5f, 0f);
            outer.pivot = new Vector2(0.5f, 0.5f);
            outer.anchoredPosition = new Vector2(0f, style.textHeight);
            outer.sizeDelta = new Vector2(24f, 24f);
            outer.localRotation = Quaternion.Euler(0f, 0f, 45f);
            UIBuilder.Sprite(outer, UITheme.ChipSprite, style.frameHovered);

            UIBuilder.Sprite(UIBuilder.Fill(UIBuilder.Rect("Inner", outer), 5f, 5f, 5f, 5f), UITheme.ChipSprite, style.panel);
        }

        private void BuildReplaces(RectTransform art)
        {
            replacesRibbon = UIBuilder.Rect("Replaces", art);
            replacesRibbon.anchorMin = new Vector2(0f, 1f);
            replacesRibbon.anchorMax = new Vector2(1f, 1f);
            replacesRibbon.pivot = new Vector2(0.5f, 1f);
            replacesRibbon.anchoredPosition = new Vector2(0f, -10f);
            replacesRibbon.sizeDelta = new Vector2(-20f, 30f);
            UIBuilder.Sprite(replacesRibbon, UITheme.ChipSprite, style.replaces);
            replacesLabel = UIBuilder.LabelIn(replacesRibbon, "Text", string.Empty, UITheme.CaptionSize - 2,
                                              style.panel, TextAlignmentOptions.Center, FontStyles.Bold);
            replacesRibbon.gameObject.SetActive(false);
        }

        private void BuildLocked(RectTransform art)
        {
            lockedStamp = UIBuilder.Rect("Locked", art);
            lockedStamp.anchorMin = lockedStamp.anchorMax = new Vector2(0.5f, 0f);
            lockedStamp.pivot = new Vector2(0.5f, 0f);
            lockedStamp.anchoredPosition = new Vector2(0f, 14f);
            lockedStamp.sizeDelta = new Vector2(180f, 38f);
            UIBuilder.Sprite(lockedStamp, UITheme.ChipSprite, style.frameHovered);
            TextMeshProUGUI text = UIBuilder.LabelIn(lockedStamp, "Text", "LOCKED IN", UITheme.LabelSize - 4,
                                                     style.panel, TextAlignmentOptions.Center, FontStyles.Bold);
            text.characterSpacing = 6f;
            lockedStamp.gameObject.SetActive(false);
        }

        private static RectTransform Centred(string name, RectTransform parent, Vector2 offset, Vector2 size)
        {
            RectTransform rect = UIBuilder.Rect(name, parent);
            rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.5f);
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = offset;
            rect.sizeDelta = size;
            return rect;
        }
    }
}
