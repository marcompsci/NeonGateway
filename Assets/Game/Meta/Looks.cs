using NeonCore;
using UnityEngine;

namespace NeonGateway
{
    /// <summary>Turns the saved player profile (NeonCore indices) into the 3D people's HumanLook, and dresses officers.</summary>
    public static class Looks
    {
        public static HumanLook FromProfile(PlayerProfile p)
        {
            var look = HumanLook.Player();
            if (p == null) return look;
            p = p.Normalized();
            look.Frame = p.Frame;
            look.Build = p.Build;
            look.SkinTone = p.SkinTone;
            look.SkinTint = Color.white;
            look.Hair = (HairStyle)Mathf.Clamp(p.Hair, 0, System.Enum.GetValues(typeof(HairStyle)).Length - 1);
            look.HairColour = Ui.ToColor(PlayerProfile.HairColours[p.HairColour].colour);
            look.Beard = p.Frame == 1 ? BeardStyle.None : (BeardStyle)Mathf.Clamp(p.Beard, 0, 5);
            look.Top = (TopKind)Mathf.Clamp(p.Top, 0, 5);
            look.TopColour = Ui.ToColor(PlayerProfile.ClothColours[p.TopColour].colour);
            look.TopPattern = ClothPattern.Solid;
            look.TopPrint = 0;
            look.Jacket = p.Jacket && look.Top != TopKind.Dress && look.Top != TopKind.Hoodie;
            look.JacketColour = new Color(0.09f, 0.09f, 0.1f);
            look.Bottom = (BottomKind)Mathf.Clamp(p.Bottom, 0, 2);
            look.BottomColour = Ui.ToColor(PlayerProfile.ClothColours[p.BottomColour].colour);
            look.BottomPattern = p.BottomColour == 9 ? ClothPattern.Denim : ClothPattern.Solid;
            look.ShoeColour = Ui.ToColor(PlayerProfile.ClothColours[p.ShoeColour].colour);
            look.Shoes = ShoeKind.Sneaker;
            look.Hat = HatKind.None;
            return look;
        }

        /// <summary>A Harbor Patrol officer: navy uniform, cap, boots.</summary>
        public static HumanLook Officer(int id)
        {
            var look = HumanLook.Random((ulong)(id * 104729 + 17));
            look.Top = TopKind.Shirt;
            look.TopColour = new Color(0.08f, 0.12f, 0.28f);
            look.TopPattern = ClothPattern.Solid;
            look.TopPrint = 0;
            look.Jacket = false;
            look.Bottom = BottomKind.Trousers;
            look.BottomColour = new Color(0.05f, 0.07f, 0.16f);
            look.BottomPattern = ClothPattern.Solid;
            look.Shoes = ShoeKind.Boot;
            look.ShoeColour = new Color(0.04f, 0.04f, 0.045f);
            look.Hat = HatKind.Cap;
            look.HatColour = new Color(0.06f, 0.09f, 0.22f);
            return look;
        }
    }
}
