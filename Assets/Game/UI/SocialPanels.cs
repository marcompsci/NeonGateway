using System;
using NeonCore;
using UnityEngine;
using UnityEngine.UI;

namespace NeonGateway
{
    /// <summary>
    /// Round 7 panels: the social prompt (pet the dog, call it, adopt at the shelter, Benny's treat, eat with a friend:
    /// it sits just above the round-6 "use this place" prompt when both show), the Tidewag Rescue House adoption sheet
    /// (pick a dog shape and coat, name them; the dog stands beside you as a preview) and the diner sheet. Sheets sit on
    /// the right like the life-sim ones, and the street waits while one is open.
    /// </summary>
    public sealed class SocialPanels
    {
        public enum Sheet { None, Shelter, Diner }

        readonly Bootstrap game;
        readonly RectTransform root, sheet, content, promptRt;
        readonly Text title, message;
        readonly NeonButton promptButton;
        public Sheet Open { get; private set; }
        public bool IsOpen => Open != Sheet.None;
        public string PromptShown { get; private set; }
        public string LastMessage => message.text;
        // Shelter choices.
        int shape, coat;
        string dogName = "";
        InputField nameField;
        NeonButton adoptButton;
        // Diner.
        FriendID dinerFriend;
        float eating;
        Text dinerLine;

        public SocialPanels(RectTransform parent, Bootstrap game)
        {
            this.game = game;
            root = Ui.Rect("Social", parent);
            Ui.Stretch(root);

            promptRt = Ui.Rect("SocialPrompt", root);
            Ui.Place(promptRt, new Vector2(0.5f, 0), new Vector2(0, 190), new Vector2(520, 76));
            promptButton = Ui.Button(promptRt, "", Ui.Good, () => game.UseSocialPrompt(), 26, 76);
            Ui.Stretch(promptButton.Rt);
            promptRt.gameObject.SetActive(false);

            var body = Ui.Panel(root, "Sheet", new Color(0.03f, 0.025f, 0.07f, 0.94f), Ui.Good);
            sheet = body.rectTransform;
            Ui.Place(sheet, new Vector2(1, 0.5f), new Vector2(-20, 0), new Vector2(720, 700));
            var bar = Ui.Rect("Bar", sheet);
            bar.anchorMin = new Vector2(0, 1); bar.anchorMax = new Vector2(1, 1); bar.pivot = new Vector2(0.5f, 1);
            bar.sizeDelta = new Vector2(0, 76); bar.anchoredPosition = Vector2.zero;
            title = Ui.Label(bar, "", 32, Ui.Cream, TextAnchor.MiddleLeft);
            Ui.Stretch(title.rectTransform, 24, 170, 0, 0);
            var close = Ui.Button(bar, "DONE", Ui.Magenta, Close, 24, 60);
            Ui.Place(close.Rt, new Vector2(1, 0.5f), new Vector2(-14, 0), new Vector2(150, 58));
            var page = Ui.Rect("Page", sheet);
            Ui.Stretch(page, 18, 18, 80, 64);
            content = Ui.Scroll(page, 12, 4);
            message = Ui.Label(sheet, "", 22, Ui.Sunset, TextAnchor.MiddleCenter, false);
            message.rectTransform.anchorMin = new Vector2(0, 0); message.rectTransform.anchorMax = new Vector2(1, 0);
            message.rectTransform.pivot = new Vector2(0.5f, 0);
            message.rectTransform.sizeDelta = new Vector2(-30, 58);
            message.rectTransform.anchoredPosition = new Vector2(0, 4);
            sheet.gameObject.SetActive(false);
        }

        void Say(string s) => message.text = s ?? "";

        /// <summary>Shows the social prompt (null hides it). `above` lifts it over the round-6 prompt when that shows too.</summary>
        public void ShowPrompt(string label, bool above)
        {
            bool on = label != null && !IsOpen && !game.Indoors && !game.Phone.IsOpen && !game.Pause.IsOpen && !game.LifeBusy;
            if (promptRt.gameObject.activeSelf != on) promptRt.gameObject.SetActive(on);
            if (on)
            {
                if (!ReferenceEquals(label, PromptShown)) promptButton.SetLabel(label);
                var y = above ? 290f : 190f;
                if (promptRt.anchoredPosition.y != y) promptRt.anchoredPosition = new Vector2(0, y);
                root.SetAsLastSibling();
            }
            PromptShown = on ? label : null;
        }

        RectTransform Begin(Sheet kind, string heading, Color rim)
        {
            Open = kind;
            sheet.gameObject.SetActive(true);
            root.SetAsLastSibling();
            title.text = heading;
            title.color = rim;
            Ui.Clear(content);
            content.anchoredPosition = Vector2.zero;
            message.text = "";
            dinerLine = null;
            nameField = null;
            adoptButton = null;
            ShowPrompt(null, false);
            return content;
        }

        RectTransform Card(Color rim)
        {
            var c = Ui.Panel(content, "Card", Ui.Card, rim);
            Ui.Column(c.rectTransform, 8, 16);
            return c.rectTransform;
        }

        public void Close() => CloseSheet();

        public void CloseSheet()
        {
            if (Open == Sheet.None) return;
            // Walking away from the diner table before eating ends the hangout without points.
            if (Open == Sheet.Diner && game.ActiveHangout != null && game.ActiveHangout.Now == Hangout.Stage.Activity) game.ActiveHangout.Now = Hangout.Stage.Together;
            Open = Sheet.None;
            eating = 0;
            sheet.gameObject.SetActive(false);
            game.SocialSheetClosed();
        }

        public void Tick(float dt)
        {
            if (Open == Sheet.Diner && eating > 0)
            {
                eating -= dt;
                if (dinerLine != null) dinerLine.text = eating > 0 ? $"Eating... {Mathf.CeilToInt(eating)}" : "";
                if (eating <= 0)
                {
                    eating = 0;
                    Say(game.EatAtDiner());
                    Rebuild();
                }
            }
        }

        // MARK: The shelter (phase 26)

        public void OpenShelter()
        {
            shape = 0; coat = (int)Pets.Residents[0].coat; dogName = Pets.Residents[0].name;
            BuildShelter();
        }

        void PickResident(int i)
        {
            var r = Pets.Residents[i];
            shape = (int)r.breed; coat = (int)r.coat;
            if (string.IsNullOrEmpty(dogName) || IsResidentName(dogName)) dogName = r.name;
            BuildShelter();
        }

        static bool IsResidentName(string n)
        {
            foreach (var r in Pets.Residents) if (r.name == n) return true;
            return false;
        }

        void BuildShelter()
        {
            var c = Begin(Sheet.Shelter, Pets.ShelterName.ToUpperInvariant(), Ui.Good);
            var s = game.Social;
            var top = Card(Ui.Good);
            if (s.HasDog)
            {
                Ui.Body(top, $"The volunteers wave: \"How's {s.DogName}?\" One dog is plenty of love: come back to say hi any time.", 22, Ui.Cream);
                return;
            }
            Ui.Body(top, $"Four dogs are waiting for a home. The adoption fee is {Ui.Credits(Pets.AdoptionFee)} and goes to the shelter. Your dog follows you on foot, rides in your car, loves a pat and waits at home when you ask.", 21, Ui.Cream);
            var names = new string[Pets.Residents.Count];
            int chosen = -1;
            for (int i = 0; i < names.Length; i++)
            {
                names[i] = Pets.Residents[i].name.ToUpperInvariant();
                if ((int)Pets.Residents[i].breed == shape && (int)Pets.Residents[i].coat == coat) chosen = i;
            }
            Ui.Choice(c, "Meet the dogs", names, chosen, PickResident, Ui.Good);
            var shapeNames = new string[Pets.Shapes.Count];
            for (int i = 0; i < shapeNames.Length; i++) shapeNames[i] = Pets.Shapes[i].Name.ToUpperInvariant();
            Ui.Choice(c, "Shape", shapeNames, shape, i => { shape = i; BuildShelter(); }, Ui.Teal);
            Ui.Body(c, Pets.Shapes[shape].Blurb, 20);
            var colours = new Color[Pets.Coats.Count];
            for (int i = 0; i < colours.Length; i++) colours[i] = Ui.ToColor(Pets.Coats[i].Main);
            Ui.Swatches(c, $"Coat: {Pets.Coats[coat].Name}", colours, coat, i => { coat = i; BuildShelter(); });
            nameField = NameBox(c, dogName, v => { dogName = v ?? ""; RefreshAdopt(); });
            adoptButton = Ui.Button(c, "", Ui.Gold, () => Say(Adopt()), 26, 72);
            RefreshAdopt();
            game.ShowShelterDog((DogBreed)shape, (DogCoat)coat);
        }

        void RefreshAdopt()
        {
            if (adoptButton == null) return;
            var clean = Pets.CleanName(dogName);
            adoptButton.SetLabel(clean == null ? "TYPE A NAME (1-12 LETTERS)" : $"ADOPT {clean.ToUpperInvariant()} · {Ui.Credits(Pets.AdoptionFee)}");
            adoptButton.Enabled = clean != null;
        }

        string Adopt()
        {
            var line = game.AdoptDog((DogBreed)shape, (DogCoat)coat, dogName);
            if (game.Social.HasDog) { CloseSheet(); game.Hud.Toast(line, Ui.Good); }
            return line;
        }

        /// <summary>For the smoke test: pick a dog and a name the way a finger would, then adopt.</summary>
        public string ScriptAdopt(int resident, int coatIndex, string name)
        {
            PickResident(resident);
            coat = coatIndex;
            BuildShelter();
            dogName = name ?? "";
            nameField?.SetTextWithoutNotify(dogName);
            RefreshAdopt();
            return Adopt();
        }

        static InputField NameBox(Transform parent, string value, Action<string> changed)
        {
            var bg = Ui.Panel(parent, "Name", new Color(1, 1, 1, 0.08f), Ui.Good);
            Ui.Size(bg, 66);
            var text = Ui.Label(bg.rectTransform, "", 26, Ui.Cream, TextAnchor.MiddleLeft, false);
            Ui.Stretch(text.rectTransform, 22, 22, 4, 4);
            text.supportRichText = false;
            text.horizontalOverflow = HorizontalWrapMode.Overflow;
            var hint = Ui.Label(bg.rectTransform, "Name your dog", 24, Ui.Dim, TextAnchor.MiddleLeft, false);
            Ui.Stretch(hint.rectTransform, 22, 22, 4, 4);
            hint.fontStyle = FontStyle.Italic;
            var input = bg.gameObject.AddComponent<InputField>();
            input.textComponent = text;
            input.placeholder = hint;
            input.lineType = InputField.LineType.SingleLine;
            input.characterLimit = Pets.MaxNameLength;
            input.targetGraphic = bg;
            input.SetTextWithoutNotify(value ?? "");
            input.onValueChanged.AddListener(q => changed?.Invoke(q));
            return input;
        }

        // MARK: The diner (phase 25)

        public void OpenDiner(FriendID f)
        {
            dinerFriend = f;
            eating = 0;
            Rebuild();
        }

        void Rebuild()
        {
            if (Open != Sheet.None && Open != Sheet.Diner) return;
            var f = Friends.Of(dinerFriend);
            var c = Begin(Sheet.Diner, "SATELLITE DINER", Ui.Sunset);
            var s = game.Social;
            var h = game.ActiveHangout;
            var card = Card(Ui.Sunset);
            if (h == null || h.Kind != HangoutKind.Diner)
            {
                Ui.Body(card, $"Good food, good company. {f.First} heads off happy.", 22, Ui.Cream);
                return;
            }
            Ui.Body(card, $"A booth by the window with {f.First}. Two diner specials: a stack of pancakes, eggs and a bottomless coffee.", 22, Ui.Cream);
            bool free = Friends.FreeDiner(s);
            Ui.Fact(card, "Bill for two", free ? "On Benny" : Ui.Credits(Friends.DinerPrice * 2), free ? Ui.Good : Ui.Cream);
            Ui.Fact(card, "Food", $"+{Friends.DinerHeal:0} health");
            dinerLine = Ui.Body(c, "", 22, Ui.Gold);
            Ui.Button(c, "EAT TOGETHER", Ui.Gold, () => { if (eating <= 0) { eating = 3f; game.Hud.Caption("[Cutlery and chatter]"); } }, 28, 72);
        }

        /// <summary>For the smoke test: skip the 3 s meal.</summary>
        public string ScriptEat()
        {
            eating = 0;
            var line = game.EatAtDiner();
            Say(line);
            Rebuild();
            return line;
        }
    }
}
