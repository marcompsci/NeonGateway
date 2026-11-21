using System;
using NeonCore;
using UnityEngine;
using UnityEngine.UI;

namespace NeonGateway
{
    /// <summary>
    /// First launch: make your character. Name, body, skin, hair, beard and clothes on the left; the live 3D
    /// person (a real HumanView in the street, framed by the camera) on the right updates with every tap. The
    /// dice picks a random look; LET'S ROLL saves it and starts the tutorial.
    /// </summary>
    public sealed class CreatePlayerScreen
    {
        public readonly Fader Fader;
        public event Action<PlayerProfile> Changed;
        public event Action<PlayerProfile> Done;
        PlayerProfile draft = new PlayerProfile();
        readonly InputField name;
        readonly Text nameHint;
        Segmented frame, build, bottom;
        Swatches skin, hairColour, topColour, bottomColour, shoeColour;
        Stepper hair, beard, top;
        NeonSwitch jacket;
        ulong dice = (ulong)DateTime.UtcNow.Ticks;

        static readonly Color[] SkinTones =
        {
            new Color(0.98f, 0.86f, 0.76f), new Color(0.95f, 0.8f, 0.68f), new Color(0.9f, 0.72f, 0.58f), new Color(0.84f, 0.64f, 0.48f),
            new Color(0.76f, 0.56f, 0.4f), new Color(0.66f, 0.46f, 0.32f), new Color(0.56f, 0.38f, 0.26f), new Color(0.45f, 0.3f, 0.2f),
            new Color(0.36f, 0.23f, 0.15f), new Color(0.27f, 0.17f, 0.11f),
        };

        static Color[] Palette((string name, Rgb colour)[] list)
        {
            var c = new Color[list.Length];
            for (int i = 0; i < list.Length; i++) c[i] = Ui.ToColor(list[i].colour);
            return c;
        }

        public CreatePlayerScreen(RectTransform parent)
        {
            var root = Ui.Rect("Create", parent);
            Ui.Stretch(root);
            Fader = new Fader(root, new Vector2(-60, 0));
            var panel = Ui.Panel(root, "Panel", Ui.Ink, Ui.Magenta);
            panel.rectTransform.anchorMin = new Vector2(0, 0); panel.rectTransform.anchorMax = new Vector2(0, 1);
            panel.rectTransform.pivot = new Vector2(0, 0.5f);
            panel.rectTransform.offsetMin = new Vector2(24, 20); panel.rectTransform.offsetMax = new Vector2(24 + 800, -20);
            var title = Ui.Label(panel.rectTransform, "WHO'S DRIVING?", 44, Ui.Magenta);
            Ui.Place(title.rectTransform, new Vector2(0, 1), new Vector2(34, -18), new Vector2(700, 60));
            var subtitle = Ui.Label(panel.rectTransform, "Make your character. You can come back to it later.", 22, Ui.Dim, TextAnchor.MiddleLeft, false);
            Ui.Place(subtitle.rectTransform, new Vector2(0, 1), new Vector2(34, -76), new Vector2(740, 32));
            var body = Ui.Rect("Body", panel.rectTransform);
            Ui.Stretch(body, 34, 30, 118, 120);
            var list = Ui.Scroll(body, 12, 4);

            // Name.
            var nameRow = Ui.Panel(list, "Name", new Color(1, 1, 1, 0.08f), Ui.Teal);
            Ui.Size(nameRow, 76);
            name = nameRow.gameObject.AddComponent<InputField>();
            var nameText = Ui.Label(nameRow.rectTransform, "", 32, Ui.Cream, TextAnchor.MiddleLeft, true);
            Ui.Stretch(nameText.rectTransform, 22, 22, 0, 0);
            nameHint = Ui.Label(nameRow.rectTransform, "Your name (2-16 letters)", 28, Ui.Dim, TextAnchor.MiddleLeft, false);
            Ui.Stretch(nameHint.rectTransform, 22, 22, 0, 0);
            nameText.supportRichText = false;
            name.textComponent = nameText;
            name.targetGraphic = nameRow;
            name.placeholder = nameHint;
            name.characterLimit = 16;
            name.lineType = InputField.LineType.SingleLine;
            name.text = draft.Name;
            name.onValueChanged.AddListener(v => { draft.Name = v; });

            frame = Ui.Choice(list, "Body", PlayerProfile.Frames, draft.Frame, i => Set(p => p.Frame = i), Ui.Magenta);
            build = Ui.Choice(list, null, PlayerProfile.Builds, draft.Build, i => Set(p => p.Build = i), Ui.Magenta);
            skin = Ui.Swatches(list, "Skin tone", SkinTones, draft.SkinTone, i => Set(p => p.SkinTone = i));
            hair = new Stepper(list, "Hair", PlayerProfile.HairStyles, draft.Hair, i => Set(p => p.Hair = i));
            hairColour = Ui.Swatches(list, "Hair colour", Palette(PlayerProfile.HairColours), draft.HairColour, i => Set(p => p.HairColour = i));
            beard = new Stepper(list, "Facial hair", PlayerProfile.Beards, draft.Beard, i => Set(p => p.Beard = i));
            top = new Stepper(list, "Top", PlayerProfile.Tops, draft.Top, i => Set(p => p.Top = i));
            topColour = Ui.Swatches(list, "Top colour", Palette(PlayerProfile.ClothColours), draft.TopColour, i => Set(p => p.TopColour = i));
            jacket = Ui.Switch(list, "Jacket over it", draft.Jacket, v => Set(p => p.Jacket = v));
            bottom = Ui.Choice(list, "Bottoms", PlayerProfile.Bottoms, draft.Bottom, i => Set(p => p.Bottom = i), Ui.Magenta);
            bottomColour = Ui.Swatches(list, "Bottoms colour", Palette(PlayerProfile.ClothColours), draft.BottomColour, i => Set(p => p.BottomColour = i));
            shoeColour = Ui.Swatches(list, "Shoes", Palette(PlayerProfile.ClothColours), draft.ShoeColour, i => Set(p => p.ShoeColour = i));

            var dice = Ui.Button(panel.rectTransform, "RANDOM", Ui.Sunset, Randomize, 28);
            Ui.Place(dice.Rt, new Vector2(0, 0), new Vector2(34, 26), new Vector2(240, 78));
            var go = Ui.Button(panel.rectTransform, "LET'S ROLL", Ui.Teal, Finish, 32);
            Ui.Place(go.Rt, new Vector2(1, 0), new Vector2(-30, 26), new Vector2(440, 78));

            var turn = Ui.Label(root, "Your character", 26, Ui.Dim, TextAnchor.LowerCenter, false);
            Ui.Place(turn.rectTransform, new Vector2(1, 0), new Vector2(-40, 30), new Vector2(600, 40));
        }

        void Set(Action<PlayerProfile> change)
        {
            change(draft);
            Changed?.Invoke(draft.Normalized());
        }

        void Randomize()
        {
            dice = dice * 6364136223846793005UL + 1442695040888963407UL;
            var keep = draft.Name;
            draft = PlayerProfile.Random(dice, keep);
            Refresh();
            Changed?.Invoke(draft.Normalized());
        }

        void Refresh()
        {
            name.SetTextWithoutNotify(draft.Name);
            frame.Set(draft.Frame); build.Set(draft.Build); skin.Set(draft.SkinTone); hair.Set(draft.Hair);
            hairColour.Set(draft.HairColour); beard.Set(draft.Beard); top.Set(draft.Top); topColour.Set(draft.TopColour);
            jacket.Set(draft.Jacket); bottom.Set(draft.Bottom); bottomColour.Set(draft.BottomColour); shoeColour.Set(draft.ShoeColour);
        }

        void Finish()
        {
            var clean = PlayerProfile.CleanName(draft.Name);
            if (clean == null)
            {
                nameHint.text = "Pick a name: 2-16 letters or numbers";
                name.text = "";
                return;
            }
            draft.Name = clean;
            Done?.Invoke(draft.Normalized());
        }

        public void Open(PlayerProfile start)
        {
            draft = (start ?? new PlayerProfile()).Clone();
            Refresh();
            Fader.Show(true);
            Changed?.Invoke(draft.Normalized());
        }

        public void Close() => Fader.Show(false);
        public bool IsOpen => Fader.Shown;
        public void Tick(float dt) => Fader.Tick(dt);

        /// <summary>For the smoke test.</summary>
        public void ScriptFinish(string playerName) { draft.Name = playerName; Finish(); }
        public void ScriptRandomize() => Randomize();

        /// <summary>‹ value › picker for long lists.</summary>
        sealed class Stepper
        {
            readonly Text value;
            readonly string[] options;
            int index;
            public Stepper(Transform parent, string label, string[] options, int start, Action<int> changed)
            {
                this.options = options;
                var row = Ui.Row(parent, 70, 12);
                var l = Ui.Label(row.transform, label, 26, Ui.Cream);
                Ui.Size(l, -1, 220, 0);
                var prev = Ui.Button(row.transform, "<", Ui.Magenta, () => { Set(index - 1); changed(index); }, 38, 64);
                Ui.Size(prev.Rt, -1, 84, 0);
                var box = Ui.Panel(row.transform, "Value", new Color(1, 1, 1, 0.06f), null, false);
                Ui.Size(box, -1, -1, 1);
                value = Ui.Label(box.rectTransform, "", 28, Ui.Teal, TextAnchor.MiddleCenter);
                Ui.Stretch(value.rectTransform);
                var next = Ui.Button(row.transform, ">", Ui.Magenta, () => { Set(index + 1); changed(index); }, 38, 64);
                Ui.Size(next.Rt, -1, 84, 0);
                Set(start);
            }

            public void Set(int i)
            {
                index = ((i % options.Length) + options.Length) % options.Length;
                value.text = options[index];
            }
        }
    }
}
