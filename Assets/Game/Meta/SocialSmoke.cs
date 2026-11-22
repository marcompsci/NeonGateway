#if UNITY_EDITOR
using System;
using System.IO;
using NeonCore;
using UnityEngine;

namespace NeonGateway
{
    /// <summary>
    /// The Round 7 social part of the Editor smoke test (FeatureSmoke.Run calls it): a hangout with a friend invited
    /// from Messages (they walk over, join the activity, the friendship grows) and a friendship perk applied; a dog
    /// adopted at the shelter that follows, sits, is petted and rides in the car; a sticker and frame placed in photo mode
    /// and captured into the gallery (and found in the saved picture); a daily challenge completed and paid; new trophies
    /// unlocked and claimed; the social block saved. One "[NG Smoke] ... ok" line each; any failure throws. The player's
    /// own social state, trophies and gallery are put back afterwards.
    /// </summary>
    public static class SocialSmoke
    {
        static void Ticks(Bootstrap game, int n, float dt) { for (int i = 0; i < n; i++) game.Tick(dt); }

        static void Need(bool ok, string what) { if (!ok) throw new Exception("round 7 social: " + what); }

        static void Shot(Bootstrap game, string name)
        {
            try
            {
                Directory.CreateDirectory("Logs/shots");
                File.WriteAllBytes(Path.Combine("Logs/shots", name), Shots.Grab(game.Camera.Cam));
            }
            catch (Exception e) { Debug.LogWarning("[NG Smoke] social shot failed: " + e.Message); }
        }

        static void At(Bootstrap game, Vec2 where, Bootstrap.LifePrompt want, float dt)
        {
            game.City.Teleport(where, Math.PI / 2);
            game.City.Pursuit.CalmDown();
            for (int i = 0; i < 40 && game.Prompt != want; i++) game.Tick(dt);
            Need(game.Prompt == want, $"no {want} prompt (got {game.Prompt})");
        }

        static void AtSocial(Bootstrap game, Vec2 where, Bootstrap.SocialPrompt want, float dt)
        {
            game.City.Teleport(where, Math.PI / 2);
            game.City.Pursuit.CalmDown();
            for (int i = 0; i < 40 && game.SocialPromptNow != want; i++) game.Tick(dt);
            Need(game.SocialPromptNow == want, $"no {want} prompt (got {game.SocialPromptNow})");
        }

        static float Dist(Vector3 a, Vector3 b) { a.y = b.y = 0; return Vector3.Distance(a, b); }

        public static void Run(Bootstrap game, float dt)
        {
            var p = game.Session.Progress;
            var savedSocial = SocialState.Of(p).Clone();
            var savedClaimed = new System.Collections.Generic.List<string>(p.ClaimedAchievements);
            var savedNotified = new System.Collections.Generic.List<string>(p.NotifiedAchievements);
            p.Round7.Social = new SocialState();
            var s = SocialState.Of(p);
            Bootstrap.ScriptSocial = true;
            try
            {
                game.RestartAtSafehouse();
                game.City.Pursuit.CalmDown();
                game.ScriptClearEvent();
                Ticks(game, 10, dt);
                p.Credits += 3000;

                // 1. Friends: Benny is invited from his Messages thread, walks over, comes fishing and joins in.
                game.SetHour(15f);
                var reply = game.Phone.ScriptInvite(FriendID.Benny, HangoutKind.Fishing);
                Need(game.ActiveHangout != null && game.ActiveHangout.Now == Hangout.Stage.Coming && game.FriendView != null, "invite not accepted: " + reply);
                Need(game.Phone.IsOpen && game.Phone.Current == PhoneUI.App.Messages, "invite isn't in Messages");
                game.Phone.Close();
                var start = game.FriendView.DrawnPosition;
                for (int i = 0; i < 60 * 30 && game.ActiveHangout.Now == Hangout.Stage.Coming; i++) game.Tick(dt);
                Need(game.ActiveHangout.Now == Hangout.Stage.Together, "the friend never arrived");
                float walked = Dist(start, game.FriendView.DrawnPosition);
                Need(walked > 3f && Dist(game.FriendView.DrawnPosition, game.PlayerView.DrawnPosition) < 4f, $"the friend didn't walk over ({walked:0.0} m walked)");
                Shot(game, "social_friend.png");
                At(game, LifeSpots.FishingSpot, Bootstrap.LifePrompt.Fish, dt);
                game.UseLifePrompt();
                Ticks(game, 5, dt);
                Need(game.ActiveHangout != null && game.ActiveHangout.Now == Hangout.Stage.Activity, $"the friend didn't join the fishing (stage {game.ActiveHangout?.Now})");
                Need(game.FriendView != null && game.FriendView.Root.activeSelf && Dist(game.FriendView.DrawnPosition, game.PlayerView.DrawnPosition) < 3f, "the friend isn't beside the player at the pier");
                Shot(game, "social_friend_pier.png");
                game.LifeUi.Close();
                Ticks(game, 5, dt);
                Need(game.ActiveHangout == null && game.LastHangout is HangoutResult hr && hr.Friend == FriendID.Benny && hr.Xp > 0, "the hangout didn't finish");
                int benny = Friends.Level(s, FriendID.Benny);
                Need(s.FriendXp[(int)FriendID.Benny] > 0 && benny >= 1, $"friendship didn't grow (xp {s.FriendXp[(int)FriendID.Benny]})");
                // The perk: Benny's free meal at his truck.
                AtSocial(game, Food.Vendors[0].At, Bootstrap.SocialPrompt.Treat, dt);
                game.City.SetHealth(40);
                int credits = p.Credits;
                game.UseSocialPrompt();
                Need(p.Credits == credits && game.City.Health > 40 && s.FreeMealDay == Bootstrap.Today && !Friends.FreeMealReady(s, Bootstrap.Today), "Benny's free meal didn't apply");
                Ticks(game, 60 * 6, dt);   // the friend walks off and is gone
                Need(game.FriendView == null, "the friend didn't head off after the hangout");
                Debug.Log($"[NG Smoke] friends ok: Benny walked over {walked:0.0} m, joined the fishing, +{game.LastHangout.Value.Xp} friendship (level {benny}), free meal at the truck (health {game.City.Health:0})");

                // 2. The dog: adopt at the shelter, it follows, sits, is petted, rides in the car and gets out again.
                AtSocial(game, SocialSpots.Shelter, Bootstrap.SocialPrompt.Adopt, dt);
                game.UseSocialPrompt();
                Ticks(game, 3, dt);
                Need(game.SocialUi.Open == SocialPanels.Sheet.Shelter && game.Frozen && game.ShelterPreviewShown, "no shelter sheet / preview dog");
                Shot(game, "social_shelter.png");
                credits = p.Credits;
                var line = game.SocialUi.ScriptAdopt(2, (int)DogCoat.Cream, "Mochi");
                Ticks(game, 3, dt);
                Need(s.HasDog && s.DogName == "Mochi" && s.Breed == DogBreed.BoardwalkFluff && s.Coat == DogCoat.Cream && p.Credits == credits - Pets.AdoptionFee, "adoption failed: " + line);
                Need(!game.SocialUi.IsOpen && !game.Frozen && game.DogView != null && game.DogView.Visible && game.DogView.VertexCount > 300, "no dog on the street after adopting");
                double walked0 = game.DogNow.Walked;
                game.ScriptStick = new Vector2(0, 1);
                Ticks(game, 60 * 5, dt);
                game.ScriptStick = Vector2.zero;
                float gap = Dist(game.DogView.Root.transform.position, game.PlayerView.DrawnPosition);
                Need(game.DogNow.Walked - walked0 > 4 * DogBrain.PPM && gap < 5f, $"the dog didn't follow (walked {(game.DogNow.Walked - walked0) / DogBrain.PPM:0.0} m, {gap:0.0} m away)");
                Shot(game, "social_dog_follow.png");
                Ticks(game, 60 * 3, dt);
                Need(game.DogNow.Mode == DogMode.Sit || game.DogNow.Mode == DogMode.Sniff, $"the dog didn't settle when the player stopped ({game.DogNow.Mode})");
                game.ScriptPlaceDog(game.City.Foot.Position + new Vec2(14, 0));
                for (int i = 0; i < 40 && game.SocialPromptNow != Bootstrap.SocialPrompt.Pet; i++) game.Tick(dt);
                Need(game.SocialPromptNow == Bootstrap.SocialPrompt.Pet, "no PET prompt next to the dog");
                game.UseSocialPrompt();
                Ticks(game, 2, dt);
                Need(s.DogPats == 1 && game.DogNow.Mode == DogMode.Petted, "the pat didn't land");
                Shot(game, "social_dog_pat.png");
                int car = game.ScriptDriveOwnCar();
                Ticks(game, 5, dt);
                Need(game.DogRiding && s.DogRides == 1, $"the dog didn't get in the car (mode {game.DogNow.Mode}, rides {s.DogRides})");
                game.ScriptStick = new Vector2(0, 1);
                Ticks(game, 60 * 2, dt);
                game.ScriptStick = Vector2.zero;
                var carView = game.ViewOf(car);
                Need(carView != null && Vector3.Distance(game.DogView.Root.transform.position, carView.Root.transform.position) < 2.5f, "the dog isn't riding in the car");
                Shot(game, "social_dog_car.png");
                Ticks(game, 90, dt);   // rolls to a stop
                for (int i = 0; i < 240 && game.City.CurrentVehicle != null; i++) { if (i % 30 == 0) game.ScriptEnterExit(); game.Tick(dt); }
                Ticks(game, 60, dt);
                Need(game.City.IsOnFoot && game.DogNow.Mode != DogMode.InCar && Dist(game.DogView.Root.transform.position, game.PlayerView.DrawnPosition) < 4f, "the dog didn't get out with the player");
                Need(game.SetDogAtHome(true) != null && game.DogNow.Mode == DogMode.AtHome, "leave at home");
                game.SetDogAtHome(false);
                Need(game.DogNow.Mode != DogMode.AtHome, "call over");
                Debug.Log($"[NG Smoke] dog ok: adopted Mochi ({Pets.Shape(s.Breed).Name}, {game.DogView.VertexCount} verts), followed {(game.DogNow.Walked - walked0) / DogBrain.PPM:0} m, sat, petted, rode in the car and got out");

                // 3. Photo stickers: a sticker and a frame placed, captured, found in the saved picture.
                game.RestartAtSafehouse();
                game.City.Pursuit.CalmDown();
                Ticks(game, 10, dt);
                game.OpenPhotoMode();
                Ticks(game, 5, dt);
                Need(game.Photo.IsOpen && game.Decor.Shown, "photo mode / decorations not shown");
                game.Decor.OpenPanel(true);
                Ticks(game, 2, dt);
                var plain = game.CapturePhoto();
                var sticker = game.Decor.AddSticker(0);
                Need(sticker != null && game.Decor.Layout.Items.Count == 1 && s.StickersPlaced == 1, "sticker not added");
                game.Decor.Move(sticker, 0.32, 0.62);
                game.Decor.SetFrame(1);
                Ticks(game, 3, dt);
                int decorated = s.DecoratedPhotos;
                var path = game.CapturePhoto();
                Need(path != null && File.Exists(path) && s.DecoratedPhotos == decorated + 1, "decorated photo not saved to the gallery");
                Need(path.StartsWith(PhotoGallery.Folder, StringComparison.Ordinal), "the photo isn't in the in-app gallery folder");
                float diff = -1, frameDiff = -1;
                if (plain != null)
                {
                    // Readable copies (the gallery's own loader marks textures non-readable to save memory).
                    var a = new Texture2D(2, 2, TextureFormat.RGB24, false);
                    var b = new Texture2D(2, 2, TextureFormat.RGB24, false);
                    if (!a.LoadImage(File.ReadAllBytes(plain), false)) a = null;
                    if (!b.LoadImage(File.ReadAllBytes(path), false)) b = null;
                    if (a != null && b != null && a.width == b.width && a.height == b.height)
                    {
                        diff = Patch(a, b, 0.32f, 0.62f);
                        frameDiff = Patch(a, b, 0.004f, 0.5f);
                    }
                    HumanLibrary.Kill(a);
                    HumanLibrary.Kill(b);
                    PhotoGallery.Delete(plain);
                }
                Need(diff > 0.12f, $"the sticker isn't in the saved picture (difference {diff:0.00})");
                Need(frameDiff > 0.12f, $"the frame isn't in the saved picture (difference {frameDiff:0.00})");
                if (Directory.Exists("Logs/shots")) File.Copy(path, Path.Combine("Logs/shots", "social_sticker_photo.png"), true);
                PhotoGallery.Delete(path);
                game.Decor.ClearAll();
                game.Photo.Close();
                game.ClosePause();
                Ticks(game, 5, dt);
                Debug.Log($"[NG Smoke] stickers ok: a star and the neon frame captured into the gallery (sticker difference {diff:0.00}, frame {frameDiff:0.00}); {s.DecoratedPhotos} decorated");

                // 4. A daily challenge: give the dog three pats, paid at once, the streak starts, the app lists the board.
                var board = s.Board;
                Challenges.Refresh(board, p, s, Bootstrap.Today);
                int pats = Challenges.IndexOf("pats3");
                board.Daily[0] = new ChallengeSlot { Def = pats, Base = s.DogPats };
                credits = p.Credits;
                int shown = game.ChallengesCompletedShown;
                for (int i = 0; i < 3; i++) game.PetDog();
                game.ScriptCheckChallenges();
                Need(board.Daily[0].Done && board.DailiesDone >= 1 && p.Credits - credits >= Challenges.All[pats].Reward, $"challenge not completed/paid ({p.Credits - credits})");
                Need(board.Streak >= 1 && game.ChallengesCompletedShown > shown, "no streak / no toast");
                game.OpenPhone(PhoneUI.App.Challenges);
                Ticks(game, 2, dt);
                Need(game.Phone.ChallengesShown == ChallengeBoard.DailyCount + 1, $"the app lists {game.Phone.ChallengesShown} challenges");
                game.Phone.Open(PhoneUI.App.Friends);
                Ticks(game, 1, dt);
                game.Phone.Open(PhoneUI.App.Dog);
                Ticks(game, 1, dt);
                game.Phone.Close();
                Ticks(game, 2, dt);
                Debug.Log($"[NG Smoke] challenges ok: \"{Challenges.All[pats].Text}\" done for +{p.Credits - credits}, {board.Streak}-day streak");

                // 5. New trophies unlock (toast) and pay when claimed.
                Ticks(game, 75, dt);
                Need(Achievements.Find("newBestFriend").IsDone(p) && p.NotifiedAchievements.Contains("newBestFriend") && p.NotifiedAchievements.Contains("goodCompany"), "round-7 trophies not announced");
                credits = p.Credits;
                var claim = game.ClaimTrophy("newBestFriend");
                Need(p.ClaimedAchievements.Contains("newBestFriend") && p.Credits == credits + Achievements.Find("newBestFriend").Reward, "trophy not claimed: " + claim);
                Debug.Log($"[NG Smoke] round 7 trophies ok: {claim} (also: Good company, Scrapbook progress {Achievements.Find("scrapbook").Progress(p)}/5)");

                // Saved: the social block in the schema-5 save.
                game.Session.Save();
                var back = SaveCodec.Decode(SaveBridge.Read(SaveCodec.UnityProgressKey));
                var bs = back != null ? SocialState.Of(back) : null;
                Need(bs != null && bs.HasDog && bs.DogName == "Mochi" && bs.FriendXp[(int)FriendID.Benny] == s.FriendXp[(int)FriendID.Benny] && bs.Board.DailiesDone == board.DailiesDone, "social block not saved");
                Debug.Log($"[NG Smoke] round 7 social save ok: schema {back.SchemaVersion}, dog {bs.DogName}, Benny {bs.FriendXp[(int)FriendID.Benny]} xp");
            }
            finally
            {
                Bootstrap.ScriptSocial = false;
                game.EndHangoutNow();
                p.Round7.Social = savedSocial;
                p.ClaimedAchievements.Clear(); p.ClaimedAchievements.AddRange(savedClaimed);
                p.NotifiedAchievements.Clear(); p.NotifiedAchievements.AddRange(savedNotified);
                game.Session.Save();
                game.RestartAtSafehouse();
                Ticks(game, 10, dt);
            }
        }

        /// <summary>Mean colour difference of a 9x9 patch at (u, v) between two pictures.</summary>
        static float Patch(Texture2D a, Texture2D b, float u, float v)
        {
            int cx = Mathf.Clamp(Mathf.RoundToInt(u * a.width), 4, a.width - 5), cy = Mathf.Clamp(Mathf.RoundToInt(v * a.height), 4, a.height - 5);
            float sum = 0;
            int n = 0;
            for (int y = -4; y <= 4; y++)
                for (int x = -4; x <= 4; x++)
                {
                    var ca = a.GetPixel(cx + x, cy + y);
                    var cb = b.GetPixel(cx + x, cy + y);
                    sum += (Mathf.Abs(ca.r - cb.r) + Mathf.Abs(ca.g - cb.g) + Mathf.Abs(ca.b - cb.b)) / 3f;
                    n++;
                }
            return sum / n;
        }
    }
}
#endif
