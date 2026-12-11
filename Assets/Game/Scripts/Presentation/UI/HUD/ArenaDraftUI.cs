using System.Text;
using TMPro;
using Unity.Collections;
using UnityEngine;
using UnityEngine.UI;
using SpaceGame.Core;
using SpaceGame.Gameplay.Arena;
using SpaceGame.Items;

namespace SpaceGame.Presentation
{
    /// <summary>
    /// The arena's artifact draft (<see cref="ArenaPhase.Drafting"/>): the screen dims, "Pick your
    /// artifact" goes up over a draining clock, and the three cards this peer's player was dealt are
    /// laid out to choose from. The pick is shown at once and confirmed by the server; while waiting
    /// for the others the picked card stays raised and <c>LOCKED IN</c>, the rest fade back, and a
    /// line under the cards shows which teammates have picked and what.
    ///
    /// <para>
    /// With a full loadout every card names the drafted artifact it would replace, and a
    /// <c>Keep my artifacts</c> button offers the alternative.
    /// </para>
    ///
    /// <para>
    /// Self-instantiating and <c>DontDestroyOnLoad</c> like <see cref="ArenaHudUI"/>, and drawn
    /// over it. Everything it shows is read from <see cref="ArenaMatch"/>'s replicated state and
    /// hands; the only thing it sends is the pick (<see cref="ArenaMatch.Choose"/>).
    /// </para>
    /// </summary>
    public class ArenaDraftUI : MonoBehaviour
    {
        // Over the arena HUD (700), under every menu: the pause menu still covers it.
        private const int SortingOrder = 710;

        private static ArenaDraftUI instance;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Bootstrap()
        {
            if (instance != null) return;

            var go = new GameObject(nameof(ArenaDraftUI));
            instance = go.AddComponent<ArenaDraftUI>();
        }

        [SerializeField] private ArenaDraftCardStyle cardStyle = new();

        [SerializeField, Min(0f)] private float cardSpacing = 48f;

        [Tooltip("Where the row of cards is centred, as a fraction of the screen.")]
        [SerializeField] private Vector2 cardsAnchor = new(0.5f, 0.46f);

        [SerializeField] private Color backdrop = new(0.01f, 0.02f, 0.04f, 0.86f);

        [SerializeField] private Color titleColour = new(0.95f, 0.82f, 0.52f, 1f);

        [Tooltip("Seconds left at which the clock turns red while this player has not picked.")]
        [SerializeField, Min(0f)] private float urgentSeconds = 3f;

        [SerializeField] private Vector2 timerBarSize = new(520f, 4f);

        private readonly ArenaDraftCard[] cards = new ArenaDraftCard[ArenaDraft.HandSize];
        private readonly StringBuilder teammates = new();

        private RectTransform root;
        private TextMeshProUGUI titleLabel;
        private TextMeshProUGUI subtitleLabel;
        private TextMeshProUGUI timerLabel;
        private Image timerFill;
        private RectTransform keepButton;
        private TextMeshProUGUI keepLabel;
        private TextMeshProUGUI teammatesLabel;

        private bool holdsScope;

        // The hand on screen, to tell a new deal from the one already shown.
        private ArenaDraftHand shown;
        private double shownFor = double.NaN;

        // The pick this peer made and has not yet seen confirmed: shown at once, so a click answers
        // in the frame it lands rather than a round trip later.
        private int localChoice = ArenaDraft.Undecided;

        private void Awake()
        {
            if (instance != null && instance != this)
            {
                Destroy(gameObject);
                return;
            }

            instance = this;
            DontDestroyOnLoad(gameObject);
            Build();
            root.gameObject.SetActive(false);
        }

        private void OnDestroy()
        {
            ReleaseScope();
            if (instance == this) instance = null;
        }

        private void Update()
        {
            ArenaMatch match = ArenaMatch.Instance;
            ArenaDraftHand hand = default;
            bool drafting = match != null && match.IsSpawned && match.State.Phase == ArenaPhase.Drafting &&
                            match.TryGetHand(match.NetworkManager.LocalClientId, out hand);

            if (root.gameObject.activeSelf != drafting) root.gameObject.SetActive(drafting);

            if (!drafting)
            {
                shownFor = double.NaN;
                ReleaseScope();
                return;
            }

            if (IsNewDeal(match, hand)) Open(match, hand);

            TakeScope();
            Render(match, hand);
        }

        // A new draft has a new end time; a hand replaced within one (the list arriving after the
        // phase on a client) has new cards.
        private bool IsNewDeal(ArenaMatch match, in ArenaDraftHand hand) =>
            !match.State.PhaseEndsAt.Equals(shownFor) ||
            !hand.Card0.Equals(shown.Card0) || !hand.Card1.Equals(shown.Card1) ||
            !hand.Card2.Equals(shown.Card2) || !hand.Replaces.Equals(shown.Replaces);

        private void Open(ArenaMatch match, in ArenaDraftHand hand)
        {
            shown = hand;
            shownFor = match.State.PhaseEndsAt;
            localChoice = ArenaDraft.Undecided;

            string replaces = hand.LoadoutFull ? TitleOf(match, Lookup(hand.Replaces)) : string.Empty;
            int count = hand.CardCount;
            float step = cardStyle.size.x + cardSpacing;

            for (int i = 0; i < cards.Length; i++)
            {
                bool dealt = i < count;
                cards[i].gameObject.SetActive(dealt);
                if (!dealt) continue;

                InventoryItem item = Lookup(hand.CardAt(i));
                string blurb = match.DraftPool != null ? match.DraftPool.BlurbOf(item) : string.Empty;

                cards[i].Show(item != null ? item.icon : null, TitleOf(match, item), blurb, replaces);
                ((RectTransform)cards[i].transform).anchoredPosition = new Vector2((i - (count - 1) * 0.5f) * step, 0f);
                cards[i].Deal(i * cardStyle.dealStagger);
            }

            keepButton.gameObject.SetActive(hand.LoadoutFull);
        }

        private void Render(ArenaMatch match, in ArenaDraftHand hand)
        {
            int choice = hand.Decided ? hand.Choice : localChoice;
            bool picking = choice == ArenaDraft.Undecided;

            for (int i = 0; i < cards.Length; i++)
                cards[i].SetLook(picking, choice == i, !picking && choice != i);

            keepLabel.text = choice == ArenaDraft.Keep ? "KEPT" : "KEEP MY ARTIFACTS";

            titleLabel.text = picking ? "PICK YOUR ARTIFACT" : "WAITING FOR THE OTHERS";
            subtitleLabel.text = $"Round {match.State.Round}  /  kept for the rest of the match";

            float left = match.SecondsLeft;
            timerLabel.text = Mathf.CeilToInt(left).ToString();
            timerLabel.color = picking && left <= urgentSeconds ? UITheme.Danger : UITheme.Bright;
            timerFill.fillAmount = match.DraftSeconds > 0f ? Mathf.Clamp01(left / match.DraftSeconds) : 0f;

            teammatesLabel.text = Teammates(match);
        }

        /// <summary>Who on this player's side has picked, and what. Empty when they play alone.</summary>
        private string Teammates(ArenaMatch match)
        {
            teammates.Clear();

            PlayerIdentity self = LocalIdentity();
            if (self == null) return string.Empty;

            for (int i = 0; i < match.HandCount; i++)
            {
                ArenaDraftHand hand = match.HandAt(i);
                PlayerIdentity mate = IdentityOf(hand.ClientId);
                if (mate == null || mate == self || mate.Team != self.Team) continue;

                string pick = !hand.Decided ? "picking..."
                            : hand.Choice == ArenaDraft.Keep ? "kept"
                            : TitleOf(match, Lookup(hand.CardAt(hand.Choice)));

                if (teammates.Length > 0) teammates.Append("      ");
                teammates.Append(mate.DisplayName).Append(":  ").Append(pick);
            }

            return teammates.ToString();
        }

        private void Pick(int choice)
        {
            if (localChoice != ArenaDraft.Undecided) return;

            ArenaMatch match = ArenaMatch.Instance;
            if (match == null || !match.TryGetHand(match.NetworkManager.LocalClientId, out ArenaDraftHand hand) ||
                hand.Decided) return;

            localChoice = choice;
            match.Choose(choice);
        }

        private static string TitleOf(ArenaMatch match, InventoryItem item) =>
            match.DraftPool != null ? match.DraftPool.TitleOf(item) : item != null ? item.itemName : string.Empty;

        private static InventoryItem Lookup(in FixedString64Bytes id) =>
            id.IsEmpty ? null : Registry<InventoryItem>.Get(id.Value);

        private static PlayerIdentity LocalIdentity()
        {
            foreach (PlayerIdentity identity in PlayerIdentity.All)
                if (identity != null && identity.IsOwner) return identity;

            return null;
        }

        private static PlayerIdentity IdentityOf(ulong clientId)
        {
            foreach (PlayerIdentity identity in PlayerIdentity.All)
                if (identity != null && identity.OwnerClientId == clientId) return identity;

            return null;
        }

        // The cards need a free cursor. Time runs on — the session is shared — and the HUD stays up
        // so the hotbar is seen taking the pick.
        private void TakeScope()
        {
            if (holdsScope) return;

            holdsScope = GameplayMenuScope.Enter(this, freezeTime: false, hideHud: false);
            UIBuilder.EnsureEventSystem();
        }

        private void ReleaseScope()
        {
            if (!holdsScope) return;

            holdsScope = false;
            GameplayMenuScope.Exit(this);
        }

        // ───────────────────────────────────────────────────────────────── build

        private void Build()
        {
            var canvasObject = new GameObject("ArenaDraftCanvas", typeof(Canvas), typeof(CanvasScaler),
                                              typeof(GraphicRaycaster));
            canvasObject.transform.SetParent(transform, false);

            var canvas = canvasObject.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = SortingOrder;
            UIScale.Configure(canvasObject.GetComponent<CanvasScaler>());

            root = UIBuilder.Fill(UIBuilder.Rect("Root", (RectTransform)canvasObject.transform));
            UIBuilder.Solid(root, backdrop);

            BuildHeader();
            BuildCards();
            BuildFooter();
        }

        // The header sits under the arena HUD's score, round and ship-part lines, which stay on top.
        private void BuildHeader()
        {
            titleLabel = UIBuilder.LabelIn(Band("Title", 0.78f, 64f), "Text", string.Empty, UITheme.HeadingSize + 14,
                                           titleColour, TextAlignmentOptions.Center, FontStyles.Bold);
            titleLabel.characterSpacing = 10f;

            subtitleLabel = UIBuilder.LabelIn(Band("Subtitle", 0.74f, 30f), "Text", string.Empty, UITheme.CaptionSize + 1,
                                              UITheme.Muted, TextAlignmentOptions.Center);

            timerLabel = UIBuilder.LabelIn(Band("Timer", 0.705f, 40f), "Text", string.Empty, UITheme.HeadingSize,
                                           UITheme.Bright, TextAlignmentOptions.Center, FontStyles.Bold);

            RectTransform track = UIBuilder.Rect("TimerBar", root);
            track.anchorMin = track.anchorMax = new Vector2(0.5f, 0.68f);
            track.pivot = new Vector2(0.5f, 0.5f);
            track.sizeDelta = timerBarSize;
            UIBuilder.Solid(track, UITheme.TrackEmpty);

            // Drains right to left as the draft's clock runs down.
            timerFill = UIBuilder.Solid(UIBuilder.Fill(UIBuilder.Rect("Fill", track)), titleColour);
            timerFill.sprite = UITheme.ChipSprite;
            timerFill.type = Image.Type.Filled;
            timerFill.fillMethod = Image.FillMethod.Horizontal;
            timerFill.fillOrigin = (int)Image.OriginHorizontal.Left;
        }

        private void BuildCards()
        {
            RectTransform row = UIBuilder.Rect("Cards", root);
            row.anchorMin = row.anchorMax = cardsAnchor;
            row.pivot = new Vector2(0.5f, 0.5f);
            row.sizeDelta = Vector2.zero;

            for (int i = 0; i < cards.Length; i++)
            {
                int choice = i;
                cards[i] = ArenaDraftCard.Build(row, $"Card{i}", cardStyle);
                cards[i].Clicked += () => Pick(choice);
            }
        }

        private void BuildFooter()
        {
            // Hung from the bottom edge of the cards, wherever the row sits on this screen.
            float cardsBottom = -cardStyle.size.y * 0.5f;

            keepButton = UIBuilder.Rect("Keep", root);
            keepButton.anchorMin = keepButton.anchorMax = cardsAnchor;
            keepButton.pivot = new Vector2(0.5f, 1f);
            keepButton.anchoredPosition = new Vector2(0f, cardsBottom - 24f);
            keepButton.sizeDelta = new Vector2(320f, 48f);

            Image background = UIBuilder.Sprite(keepButton, UITheme.ChipSprite, UITheme.PanelRaised);
            UIBuilder.Clickable(keepButton, background, UITheme.PanelRaised,
                Color.Lerp(UITheme.PanelRaised, titleColour, 0.35f)).onClick.AddListener(() => Pick(ArenaDraft.Keep));
            UIBuilder.Sprite(UIBuilder.Fill(UIBuilder.Rect("Edge", keepButton)), UITheme.OutlineSprite, cardStyle.frame);
            keepLabel = UIBuilder.LabelIn(keepButton, "Text", string.Empty, UITheme.CaptionSize + 1, titleColour,
                                          TextAlignmentOptions.Center, FontStyles.Bold);
            keepLabel.characterSpacing = 4f;
            keepButton.gameObject.SetActive(false);

            RectTransform mates = UIBuilder.Rect("Teammates", root);
            mates.anchorMin = mates.anchorMax = cardsAnchor;
            mates.pivot = new Vector2(0.5f, 1f);
            mates.anchoredPosition = new Vector2(0f, cardsBottom - 24f - 48f - 16f);
            mates.sizeDelta = new Vector2(1400f, 32f);
            teammatesLabel = UIBuilder.Label(mates, string.Empty, UITheme.LabelSize - 2, UITheme.Muted,
                                             TextAlignmentOptions.Center);
        }

        /// <summary>A full-width strip centred at <paramref name="y"/> (a fraction of the screen).</summary>
        private RectTransform Band(string name, float y, float height)
        {
            RectTransform rect = UIBuilder.Rect(name, root);
            rect.anchorMin = new Vector2(0f, y);
            rect.anchorMax = new Vector2(1f, y);
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.sizeDelta = new Vector2(0f, height);
            return rect;
        }
    }
}
