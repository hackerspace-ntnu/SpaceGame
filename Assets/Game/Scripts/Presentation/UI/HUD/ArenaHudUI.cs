using TMPro;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.UI;
using SpaceGame.Characters;
using SpaceGame.Core;
using SpaceGame.Gameplay;
using SpaceGame.Gameplay.Arena;

namespace SpaceGame.Presentation
{
    /// <summary>
    /// The arena's scoreboard: the score and round at the top of the screen, how many each side
    /// has left, and a centre banner for whatever the match is doing — waiting, counting down, a
    /// round's result, the match's result with a way back to the menu. In capture the flag — where
    /// the flag is a ship part — the round line carries the clock, a line under it says where the
    /// part is, a toast calls out every time it changes hands, and whoever carries it gets a
    /// pulsing badge in their team's colour so they cannot miss that it is them.
    ///
    /// <para>
    /// Self-instantiating and <c>DontDestroyOnLoad</c> like the other in-game overlays, and dormant
    /// until an <see cref="ArenaMatch"/> exists. Everything it shows is read from
    /// <see cref="ArenaMatch.State"/> and <see cref="ArenaFlag.State"/>, which replicate, so a client
    /// shows exactly what the host does.
    /// Read every frame rather than on change, because the countdown ticks every frame anyway.
    /// </para>
    /// </summary>
    public class ArenaHudUI : MonoBehaviour
    {
        // Over the player HUD and world prompts, under every menu: the pause menu covers it.
        private const int SortingOrder = 700;

        private static ArenaHudUI instance;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Bootstrap()
        {
            if (instance != null) return;

            var go = new GameObject(nameof(ArenaHudUI));
            instance = go.AddComponent<ArenaHudUI>();
        }

        [SerializeField] private Vector2 scorePanelSize = new(620f, 96f);
        [SerializeField] private Vector2 bannerSize = new(900f, 120f);

        [Header("Ship part")]
        [Tooltip("Seconds a 'took / dropped / returned' toast stays up, its fade included.")]
        [SerializeField, Min(0.1f)] private float toastSeconds = 2.5f;

        [SerializeField, Min(0.01f)] private float toastFadeSeconds = 0.5f;

        [SerializeField] private Vector2 badgeSize = new(560f, 96f);

        [Tooltip("Seconds per pulse of the carrier's badge.")]
        [SerializeField, Min(0.1f)] private float badgePulseSeconds = 0.9f;

        [Tooltip("How much the badge grows at the top of a pulse, as a fraction of its size.")]
        [SerializeField, Range(0f, 0.3f)] private float badgePulseScale = 0.05f;

        private RectTransform root;
        private TextMeshProUGUI team0Label;
        private TextMeshProUGUI team1Label;
        private TextMeshProUGUI scoreLabel;
        private TextMeshProUGUI roundLabel;
        private TextMeshProUGUI flagLabel;
        private TextMeshProUGUI toastLabel;
        private RectTransform badge;
        private Image badgeBackground;
        private Image badgeIcon;
        private TextMeshProUGUI bannerLabel;
        private TextMeshProUGUI bannerDetail;
        private RectTransform leaveButton;

        // Whether this overlay currently holds the cursor, so the result screen's button can be clicked.
        private bool holdsScope;

        // The ship part as last seen, to call out the moment it changes hands.
        private ArenaFlagStatus seenStatus;
        private ulong seenCarrierId;
        private string seenCarrierName;
        private float toastShownAt = float.NegativeInfinity;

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
            bool shown = match != null && match.IsSpawned;

            if (root.gameObject.activeSelf != shown) root.gameObject.SetActive(shown);

            if (!shown)
            {
                ReleaseScope();
                return;
            }

            Render(match, match.State);
        }

        private void Render(ArenaMatch match, in ArenaMatchState state)
        {
            bool flagMatch = state.Mode == ArenaMode.CaptureTheFlag;

            // Nobody stays down in capture the flag, so a head count says nothing there.
            team0Label.text = flagMatch ? VersusRules.TeamName(0) : $"{VersusRules.TeamName(0)}  {state.AliveTeam0} left";
            team0Label.color = TeamColor(0);
            team1Label.text = flagMatch ? VersusRules.TeamName(1) : $"{state.AliveTeam1} left  {VersusRules.TeamName(1)}";
            team1Label.color = TeamColor(1);

            scoreLabel.text = $"{state.ScoreTeam0}  -  {state.ScoreTeam1}";
            roundLabel.text = RoundLine(match, state);

            RenderFlag(match, state);

            bool matchOver = state.Phase == ArenaPhase.MatchOver;
            Banner(match, state, out string headline, out string detail, out Color tint);

            bannerLabel.text = headline;
            bannerLabel.color = tint;
            bannerDetail.text = detail;
            bannerLabel.gameObject.SetActive(!string.IsNullOrEmpty(headline));
            bannerDetail.gameObject.SetActive(!string.IsNullOrEmpty(detail));
            leaveButton.gameObject.SetActive(matchOver);

            if (matchOver) TakeScope();
            else ReleaseScope();
        }

        /// <summary>The mode, the round, the target — and, in a live flag round, the time left on it.</summary>
        private static string RoundLine(ArenaMatch match, in ArenaMatchState state)
        {
            string line = state.Round > 0
                ? $"{state.Mode.DisplayName()}  /  round {state.Round}  /  first to {match.RoundsToWin}"
                : $"{state.Mode.DisplayName()}  /  first to {match.RoundsToWin}";

            if (state.Mode != ArenaMode.CaptureTheFlag || state.Phase != ArenaPhase.Fighting) return line;

            int seconds = Mathf.CeilToInt(match.SecondsLeft);
            return $"{line}  /  {seconds / 60}:{seconds % 60:00}";
        }

        /// <summary>
        /// Where the ship part is, under the round line; the toast when it changes hands; the badge
        /// when this peer's player carries it. Only in a capture-the-flag match.
        /// </summary>
        private void RenderFlag(ArenaMatch match, in ArenaMatchState state)
        {
            ArenaFlag flag = match.Flag;
            bool shown = state.Mode == ArenaMode.CaptureTheFlag && flag != null && flag.IsSpawned &&
                         state.Phase != ArenaPhase.MatchOver;

            if (flagLabel.gameObject.activeSelf != shown) flagLabel.gameObject.SetActive(shown);
            if (!shown)
            {
                ShowToast();
                ShowBadge(null, null);
                return;
            }

            ArenaFlagState at = flag.State;
            PlayerIdentity carrier = null;
            if (at.Status == ArenaFlagStatus.Carried && flag.TryGetCarrier(at.CarrierId, out NetworkObject carrierObject))
                carrierObject.TryGetComponent(out carrier);

            NoteChangeOfHands(state, at, carrier);
            ShowToast();
            ShowBadge(carrier != null && carrier.IsOwner ? carrier : null, flag.Icon);

            flagLabel.color = UITheme.Bright;

            switch (at.Status)
            {
                case ArenaFlagStatus.Carried when carrier != null:
                    flagLabel.color = TeamColor(carrier.Team);
                    flagLabel.text = carrier.IsOwner
                        ? "You have the ship part"
                        : $"{carrier.DisplayName} has the ship part";
                    return;

                case ArenaFlagStatus.Dropped:
                    flagLabel.text = $"Ship part dropped - back to the centre in {Mathf.CeilToInt(flag.SecondsUntilReturn)}";
                    return;

                default:
                    flagLabel.text = "Ship part at the centre";
                    return;
            }
        }

        /// <summary>
        /// Raises a toast when the part changes hands mid-round: taken, dropped, or back at the
        /// centre on its own. A round's start and a capture are the banner's to announce.
        /// </summary>
        private void NoteChangeOfHands(in ArenaMatchState state, in ArenaFlagState at, PlayerIdentity carrier)
        {
            // A carrier whose player object has not arrived here yet: wait for it, so the toast can name them.
            if (at.Status == ArenaFlagStatus.Carried && carrier == null) return;

            bool changed = at.Status != seenStatus ||
                           (at.Status == ArenaFlagStatus.Carried && at.CarrierId != seenCarrierId);

            if (changed && state.Phase == ArenaPhase.Fighting)
            {
                if (at.Status == ArenaFlagStatus.Carried)
                    Toast(carrier.IsOwner ? "You took the ship part!" : $"{carrier.DisplayName} took the ship part!",
                          TeamColor(carrier.Team));
                else if (at.Status == ArenaFlagStatus.Dropped && seenStatus == ArenaFlagStatus.Carried)
                    Toast($"{seenCarrierName} dropped the ship part!", UITheme.Bright);
                else if (at.Status == ArenaFlagStatus.Home && seenStatus == ArenaFlagStatus.Dropped)
                    Toast("The ship part is back at the centre", UITheme.Bright);
            }

            seenStatus = at.Status;
            seenCarrierId = at.CarrierId;
            if (carrier != null) seenCarrierName = carrier.IsOwner ? "You" : carrier.DisplayName;
        }

        private void Toast(string text, Color colour)
        {
            toastLabel.text = text;
            toastLabel.color = colour;
            toastShownAt = Time.unscaledTime;
        }

        /// <summary>Shows the current toast, fading over its last moments, or hides it once it is over.</summary>
        private void ShowToast()
        {
            float left = toastSeconds - (Time.unscaledTime - toastShownAt);
            bool shown = left > 0f;

            if (toastLabel.gameObject.activeSelf != shown) toastLabel.gameObject.SetActive(shown);
            if (shown) toastLabel.alpha = Mathf.Clamp01(left / toastFadeSeconds);
        }

        /// <summary>The pulsing badge that tells <paramref name="carrier"/> — this peer's player — it has the part.</summary>
        private void ShowBadge(PlayerIdentity carrier, Sprite icon)
        {
            bool shown = carrier != null;
            if (badge.gameObject.activeSelf != shown) badge.gameObject.SetActive(shown);
            if (!shown) return;

            float wave = 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * 2f * Mathf.PI / badgePulseSeconds);
            badge.localScale = Vector3.one * (1f + badgePulseScale * wave);

            Color team = TeamColor(carrier.Team);
            team.a = Mathf.Lerp(0.75f, 0.95f, wave);
            badgeBackground.color = team;

            badgeIcon.sprite = icon;
            badgeIcon.enabled = icon != null;
        }

        private static void Banner(ArenaMatch match, in ArenaMatchState state,
                                   out string headline, out string detail, out Color tint)
        {
            tint = UITheme.Bright;
            detail = string.Empty;

            bool flagMatch = state.Mode == ArenaMode.CaptureTheFlag;
            float secondsLeft = match.SecondsLeft;

            switch (state.Phase)
            {
                // A side with no players gets an NPC, so this only lasts while players are arriving.
                case ArenaPhase.Waiting:
                    headline = "Waiting for players";
                    detail = "The first round starts once everyone has arrived.";
                    return;

                case ArenaPhase.Drafting:
                    // ArenaDraftUI covers the screen for anyone dealt a hand; this is for anyone it was not.
                    bool dealt = match.TryGetHand(match.NetworkManager.LocalClientId, out _);
                    headline = dealt ? string.Empty : "Artifacts are being picked";
                    detail = dealt ? string.Empty : $"Round {state.Round} starts after the pick.";
                    return;

                case ArenaPhase.Countdown:
                    headline = $"Round {state.Round} in {Mathf.CeilToInt(secondsLeft)}";
                    detail = flagMatch
                        ? "Take the ship part from the centre to your base.  More weapons are on the pads."
                        : "Your artifacts are in your hotbar.  More weapons are on the pads.";
                    return;

                case ArenaPhase.RoundOver:
                    if (state.RoundWinner >= 0)
                    {
                        headline = flagMatch
                            ? $"{VersusRules.TeamName(state.RoundWinner)} brings the ship part home"
                            : $"{VersusRules.TeamName(state.RoundWinner)} takes the round";
                        tint = TeamColor(state.RoundWinner);
                    }
                    else
                    {
                        headline = flagMatch ? "Time's up" : "Nobody left standing";
                        detail = "Draw - the round is played again.";
                    }
                    return;

                case ArenaPhase.MatchOver:
                    headline = $"{VersusRules.TeamName(state.RoundWinner)} wins the match";
                    tint = TeamColor(state.RoundWinner);
                    detail = $"{state.ScoreTeam0}  -  {state.ScoreTeam1}";
                    return;

                default:
                    PlayerController local = GameplayMenuScope.FindLocalPlayer();
                    bool down = local != null && local.IsDead;
                    if (down && flagMatch)
                    {
                        float respawn = match.LocalRespawnSecondsLeft;
                        headline = "Down";
                        detail = respawn > 0f
                            ? $"Back at your base in {Mathf.CeilToInt(respawn)}."
                            : "Coming back at your base.";
                        tint = UITheme.Danger;
                    }
                    else if (down)
                    {
                        headline = "Eliminated";
                        detail = "Spectating until the round ends.  WASD to fly, Space/Ctrl up and down.";
                        tint = UITheme.Danger;
                    }
                    else
                    {
                        headline = string.Empty;
                    }
                    return;
            }
        }

        private static Color TeamColor(int team) => ArenaTeamColors.Of(team);

        // The result screen needs a free cursor to press its button. GameplayMenuScope is the one
        // owner of cursor and input; time is not frozen, since the session is shared.
        private void TakeScope()
        {
            if (holdsScope) return;

            holdsScope = GameplayMenuScope.Enter(this, freezeTime: false);
            UIBuilder.EnsureEventSystem();
        }

        private void ReleaseScope()
        {
            if (!holdsScope) return;

            holdsScope = false;
            GameplayMenuScope.Exit(this);
        }

        private void Leave()
        {
            ReleaseScope();
            SessionExit.ToMainMenu(saveWorld: false);
        }

        // ───────────────────────────────────────────────────────────────── build

        private void Build()
        {
            var canvasObject = new GameObject("ArenaCanvas", typeof(Canvas), typeof(CanvasScaler),
                                              typeof(GraphicRaycaster));
            canvasObject.transform.SetParent(transform, false);

            var canvas = canvasObject.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = SortingOrder;
            UIScale.Configure(canvasObject.GetComponent<CanvasScaler>());

            root = UIBuilder.Fill(UIBuilder.Rect("Root", (RectTransform)canvasObject.transform));

            BuildScore();
            BuildBadge();
            BuildBanner();
        }

        private void BuildScore()
        {
            RectTransform panel = Centered("Score", new Vector2(0.5f, 1f), new Vector2(0f, -24f), scorePanelSize);
            panel.pivot = new Vector2(0.5f, 1f);
            UIBuilder.Sprite(panel, UITheme.PanelSprite, UITheme.Panel);

            float third = scorePanelSize.x / 3f;

            team0Label = UIBuilder.LabelIn(UIBuilder.Slice(panel, "Team0", 16f, third - 16f), "Text",
                string.Empty, UITheme.LabelSize, UITheme.Bright, TextAlignmentOptions.Left, FontStyles.Bold);

            RectTransform middle = UIBuilder.Slice(panel, "Middle", third, third);
            scoreLabel = UIBuilder.LabelIn(middle, "Score", string.Empty, UITheme.TitleSize / 2 + 8,
                UITheme.Bright, TextAlignmentOptions.Center, FontStyles.Bold);

            team1Label = UIBuilder.LabelIn(UIBuilder.Slice(panel, "Team1", 2f * third, third - 16f), "Text",
                string.Empty, UITheme.LabelSize, UITheme.Bright, TextAlignmentOptions.Right, FontStyles.Bold);

            RectTransform roundRow = Centered("Round", new Vector2(0.5f, 1f),
                new Vector2(0f, -24f - scorePanelSize.y - 4f), new Vector2(scorePanelSize.x, 28f));
            roundRow.pivot = new Vector2(0.5f, 1f);
            roundLabel = UIBuilder.LabelIn(roundRow, "Text", string.Empty, UITheme.CaptionSize,
                UITheme.Muted, TextAlignmentOptions.Center);

            RectTransform flagRow = Centered("Flag", new Vector2(0.5f, 1f),
                new Vector2(0f, -24f - scorePanelSize.y - 4f - 28f), new Vector2(scorePanelSize.x, 32f));
            flagRow.pivot = new Vector2(0.5f, 1f);
            flagLabel = UIBuilder.LabelIn(flagRow, "Text", string.Empty, UITheme.LabelSize,
                UITheme.Bright, TextAlignmentOptions.Center, FontStyles.Bold);
            flagLabel.gameObject.SetActive(false);

            RectTransform toastRow = Centered("Toast", new Vector2(0.5f, 1f),
                new Vector2(0f, -24f - scorePanelSize.y - 4f - 28f - 32f - 12f), new Vector2(bannerSize.x, 44f));
            toastRow.pivot = new Vector2(0.5f, 1f);
            toastLabel = UIBuilder.LabelIn(toastRow, "Text", string.Empty, UITheme.HeadingSize,
                UITheme.Bright, TextAlignmentOptions.Center, FontStyles.Bold);
            toastLabel.gameObject.SetActive(false);
        }

        /// <summary>The carrier's badge: low in the middle of the screen, over the hotbar, in the team's colour.</summary>
        private void BuildBadge()
        {
            badge = Centered("CarrierBadge", new Vector2(0.5f, 0.22f), Vector2.zero, badgeSize);
            badgeBackground = UIBuilder.Sprite(badge, UITheme.PanelSprite, UITheme.Panel);

            float iconSide = badgeSize.y - 16f;
            RectTransform iconRect = UIBuilder.Rect("Icon", badge);
            iconRect.anchorMin = iconRect.anchorMax = new Vector2(0f, 0.5f);
            iconRect.pivot = new Vector2(0f, 0.5f);
            iconRect.anchoredPosition = new Vector2(12f, 0f);
            iconRect.sizeDelta = new Vector2(iconSide, iconSide);
            badgeIcon = UIBuilder.Sprite(iconRect, null, Color.white, Image.Type.Simple);
            badgeIcon.preserveAspect = true;

            RectTransform text = UIBuilder.Fill(UIBuilder.Rect("Text", badge), iconSide + 24f, 8f, 16f, 8f);
            RectTransform title = UIBuilder.Rect("Title", text);
            title.anchorMin = new Vector2(0f, 0.45f);
            title.anchorMax = Vector2.one;
            title.offsetMin = title.offsetMax = Vector2.zero;
            UIBuilder.Label(title, "YOU HAVE THE SHIP PART", UITheme.HeadingSize, UITheme.Bright,
                TextAlignmentOptions.Left, FontStyles.Bold);

            RectTransform detail = UIBuilder.Rect("Detail", text);
            detail.anchorMin = Vector2.zero;
            detail.anchorMax = new Vector2(1f, 0.45f);
            detail.offsetMin = detail.offsetMax = Vector2.zero;
            UIBuilder.Label(detail, "Get it to your base!", UITheme.LabelSize,
                UITheme.Bright, TextAlignmentOptions.Left);

            badge.gameObject.SetActive(false);
        }

        private void BuildBanner()
        {
            RectTransform banner = Centered("Banner", new Vector2(0.5f, 0.62f), Vector2.zero, bannerSize);

            RectTransform headline = UIBuilder.Rect("Headline", banner);
            headline.anchorMin = new Vector2(0f, 0.45f);
            headline.anchorMax = Vector2.one;
            headline.offsetMin = headline.offsetMax = Vector2.zero;
            bannerLabel = UIBuilder.Label(headline, string.Empty, UITheme.TitleSize / 2 + 12, UITheme.Bright,
                TextAlignmentOptions.Center, FontStyles.Bold);

            RectTransform detail = UIBuilder.Rect("Detail", banner);
            detail.anchorMin = Vector2.zero;
            detail.anchorMax = new Vector2(1f, 0.45f);
            detail.offsetMin = detail.offsetMax = Vector2.zero;
            bannerDetail = UIBuilder.Label(detail, string.Empty, UITheme.LabelSize, UITheme.Muted,
                TextAlignmentOptions.Center);

            leaveButton = Centered("BackToMenu", new Vector2(0.5f, 0.62f),
                new Vector2(0f, -bannerSize.y * 0.5f - 48f), new Vector2(320f, 64f));
            Image background = UIBuilder.Sprite(leaveButton, UITheme.ChipSprite, UITheme.Accent);
            UIBuilder.Clickable(leaveButton, background, UITheme.Accent,
                Color.Lerp(UITheme.Accent, Color.white, 0.25f)).onClick.AddListener(Leave);
            UIBuilder.LabelIn(leaveButton, "Text", "Back to menu", UITheme.LabelSize, UITheme.Bright,
                TextAlignmentOptions.Center, FontStyles.Bold);
            leaveButton.gameObject.SetActive(false);
        }

        private RectTransform Centered(string name, Vector2 anchor, Vector2 offset, Vector2 size)
        {
            RectTransform rect = UIBuilder.Rect(name, root);
            rect.anchorMin = rect.anchorMax = anchor;
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = offset;
            rect.sizeDelta = size;
            return rect;
        }
    }
}
