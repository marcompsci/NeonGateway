#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using NeonCore;
using UnityEngine;

namespace NeonGateway
{
    /// <summary>
    /// Round 9 loot smoke (FeatureSmoke calls Run): find a clue and open a 4-digit, a 6-digit and a word safe with it;
    /// three wrong tries trip the alarm and the police come; a stash glows only when looked at and is found; a mansion
    /// supercar stolen, delivered and sold, another kept (both prices exact); a junkyard wreck bought, towed home and
    /// rebuilt through every stage; a watch mission finished, the watch stored at home, saved and shown in the case;
    /// carried loot lost on death; a side job paid; story jobs ungated; ~0 bytes allocated per frame while looting.
    /// Renders safe_clue_and_dial, safe_clue and mansion_supercar_keep_or_sell (with their UI) into Logs/shots.
    /// One "[NG Smoke] ... ok" line per area; any failure throws.
    /// </summary>
    public static class LootSmoke9
    {
        static void Ticks(Bootstrap game, int n, float dt) { for (int i = 0; i < n; i++) game.Tick(dt); }
        static void Need(bool ok, string what) { if (!ok) throw new Exception("loot9: " + what); }

        public static void Run(Bootstrap game, float dt, string shots = "Logs/shots")
        {
            var p = game.Session.Progress;
            game.RestartAtSafehouse();
            Ticks(game, 10, dt);
            int creditsWere = p.Credits;
            try
            {
                Safes(game, dt, p, shots);
                Alarm(game, dt, p);
                StashAndStore(game, dt, p);
                Lost(game, dt, p);
                Cars(game, dt, p, shots);
                Junkyard(game, dt, p);
                Watch(game, dt, p);
                Side(game, dt, p);
                FreePlay(game);
            }
            finally
            {
                if (game.InLootRoom) game.LeaveLootRoom(true);
                game.LootUi.CloseSheet();
                if (game.Indoors) { game.LeaveRoom(); Ticks(game, 30, dt); }
                game.DropSideJob(false);
                game.City.Pursuit.CalmDown();
                if (game.Phone.IsOpen) game.Phone.Close();
                p.Credits = Math.Max(p.Credits, creditsWere);
                game.RestartAtSafehouse();
                Ticks(game, 10, dt);
            }
        }

        static void At(Bootstrap game, AnchorKind kind, int index, float dt, double dx = 0, double dy = -4)
        {
            var a = StateAnchors.Get(kind, index);
            if (game.City.CurrentVehicle != null) { game.ScriptEnterExit(); Ticks(game, 70, dt); }
            game.City.Teleport(a.Position + new Vec2(dx * Units.PointsPerMetre, dy * Units.PointsPerMetre), Math.PI / 2);
            game.City.Pursuit.CalmDown();
            Ticks(game, 20, dt);
        }

        static void Enter(Bootstrap game, AnchorKind kind, int index, float dt)
        {
            At(game, kind, index, dt);
            Need(game.LootPromptNow == Bootstrap.LootPrompt.Enter && game.LootPromptIndex == index, $"no break-in prompt at {kind} {index} ({game.LootPromptNow})");
            game.UseLootPrompt();
            Ticks(game, 5, dt);
            Need(game.InLootRoom && game.Frozen, $"not inside the {kind}");
        }

        /// <summary>The code, read off the clue the way a player would (the lines, or the circled days).</summary>
        static string ReadClue(SafeDef s)
        {
            if (s.Clue == ClueKind.Calendar) return string.Concat(Array.ConvertAll(s.Circled, d => d.ToString()));
            foreach (var l in s.ClueLines)
            {
                var t = l.Replace(" ", "");
                if (t.Length == s.Length && (s.IsWord ? t.ToUpperInvariant() == t && char.IsLetter(t[0]) : char.IsDigit(t[0]))) return t;
                int at = l.IndexOf(": ", StringComparison.Ordinal);
                if (at >= 0 && l.Substring(at + 2).Replace(" ", "").Length == s.Length) return l.Substring(at + 2).Replace(" ", "");
            }
            return null;
        }

        static void Restock(Bootstrap game, AnchorKind kind, int index)
        {
            var s = game.Loot9;
            var id = NeonCore.Safes.IdOf(kind, index);
            if (s.SafeOpenedAt.ContainsKey(id)) s.SafeOpenedAt[id] = game.Session.Now - NeonCore.Safes.RefillSeconds - 1;
        }

        // MARK: Phase 23: three safes, three kinds of code

        static void Safes(Bootstrap game, float dt, PlayerProgress p, string shots)
        {
            var kinds = new HashSet<SafeCodeKind>();
            var places = new List<(AnchorKind, int)>();
            // A 4-digit (house), a 6-digit (mansion 0) and a word (cabin).
            places.Add((AnchorKind.House, 0));
            places.Add((AnchorKind.Mansion, 0));
            places.Add((AnchorKind.MountainCabin, 0));
            foreach (var (kind, index) in places)
            {
                Restock(game, kind, index);
                Enter(game, kind, index, dt);
                var room = game.LootRoomNow;
                var safe = room.Safe;
                kinds.Add(safe.CodeKind);
                Need(game.ScriptLootWalkTo("clue"), $"can't face the clue in the {kind}");
                Ticks(game, 3, dt);
                Need(game.LootUi.PromptShown != null, "no clue prompt");
                game.UseLootPrompt();
                Ticks(game, 3, dt);
                Need(game.LootUi.Open == LootPanels.Sheet.Clue && game.Loot9.CluesRead.Contains(safe.ClueKey), "clue close-up didn't open");
                string code = ReadClue(safe);
                Need(code == safe.Code, $"the {safe.Clue} clue reads {code}, the code is {safe.Code}");
                if (kind == AnchorKind.Mansion && shots != null) File.WriteAllBytes(Path.Combine(shots, "safe_clue.png"), GrabUi(game));
                game.LootUi.CloseSheet();
                Need(game.ScriptLootWalkTo("safe"), "can't face the safe");
                game.UseLootPrompt();
                Ticks(game, 2, dt);
                Need(game.LootUi.Open == LootPanels.Sheet.Safe, "safe sheet didn't open");
                int hapticsBefore = Haptics.Count;
                int carriedBefore = game.Loot9.CarriedValue;
                if (safe.IsWord) game.LootUi.SetWheels(code);
                else
                {
                    game.LootUi.ScriptType(code.Substring(0, code.Length - 2));
                    if (kind == AnchorKind.Mansion && shots != null) { Ticks(game, 2, dt); File.WriteAllBytes(Path.Combine(shots, "safe_clue_and_dial.png"), GrabUi(game)); }
                    game.LootUi.ScriptType(code.Substring(code.Length - 2));
                }
                Need(Haptics.Count > hapticsBefore || !Haptics.Enabled, "no haptic ticks on the dial/keypad");
                var r = game.LootUi.Enter();
                Ticks(game, 3, dt);
                Need(r == SafeTry.Opened, $"{safe.CodeKind} safe didn't open with {code}: {r}");
                Need(game.Loot9.CarriedValue > carriedBefore, "nothing carried out of the safe");
                Debug.Log($"[NG Smoke] safe ok: {kind} {safe.CodeKind} code from a {safe.Clue} ({safe.ClueSpot}), carried now {Ui.Credits(game.Loot9.CarriedValue)}");
                Need(game.ScriptLootWalkTo("exit"), "can't find the door");
                game.UseLootPrompt();
                Ticks(game, 5, dt);
                Need(!game.InLootRoom && !game.Frozen, "didn't leave the room");
            }
            Need(kinds.Contains(SafeCodeKind.Digits4) && kinds.Contains(SafeCodeKind.Digits6) && kinds.Contains(SafeCodeKind.Word), "not every kind of safe was opened");
            Debug.Log("[NG Smoke] safes ok: 4-digit, 6-digit and word safes opened from clues found in their rooms");
        }

        // MARK: Three wrong tries

        static void Alarm(Bootstrap game, float dt, PlayerProgress p)
        {
            Restock(game, AnchorKind.House, 1);
            Enter(game, AnchorKind.House, 1, dt);
            var safe = game.LootRoomNow.Safe;
            Need(game.ScriptLootWalkTo("safe"), "can't face the house 1 safe");
            game.UseLootPrompt();
            string wrong = safe.Code[0] == '9' ? "1" + safe.Code.Substring(1) : "9" + safe.Code.Substring(1);
            if (safe.IsWord) wrong = safe.Code[0] == 'Z' ? "A" + safe.Code.Substring(1) : "Z" + safe.Code.Substring(1);
            int alarms = game.Loot9.AlarmsTripped;
            SafeTry last = SafeTry.Invalid;
            for (int i = 0; i < 3; i++)
            {
                if (safe.IsWord) game.LootUi.SetWheels(wrong); else game.LootUi.ScriptType(wrong);
                last = game.LootUi.Enter();
            }
            Need(last == SafeTry.Alarm && game.AlarmRunning && game.Loot9.AlarmsTripped == alarms + 1, $"third wrong try: {last}, alarm {game.AlarmRunning}");
            game.LootUi.CloseSheet();
            game.ScriptAlarmNow();
            Ticks(game, 5, dt);
            Need(!game.InLootRoom, "the alarm didn't put the player outside");
            Ticks(game, 5, dt);
            int stars = game.City.Pursuit.Heat.Stars;
            Need(stars >= 3, $"the alarm brought {stars} stars");
            Debug.Log($"[NG Smoke] alarm ok: 3 wrong tries, police at {stars} stars when the timer ran out");
            game.City.Pursuit.CalmDown();
        }

        // MARK: Phase 24 stash, phase 28 storing it, ~0 alloc

        static void StashAndStore(Bootstrap game, float dt, PlayerProgress p)
        {
            Enter(game, AnchorKind.StashHouse, 0, dt);
            var room = game.LootRoomNow;
            Need(room.Stashes.Count >= 2, "no stash spots");
            var s = game.Loot9;
            foreach (var d in room.Stashes) s.StashTaken.Remove(d.Id);
            game.ScriptLootFaceAway("stash0");
            for (int i = 0; i < 30; i++) game.ScriptLootFrame(dt);
            Need(game.StashGlow(0) < 0.01f, $"stash glows while looking away ({game.StashGlow(0):0.00})");
            Need(game.ScriptLootWalkTo("stash0"), "can't face the stash");
            for (int i = 0; i < 30; i++) game.ScriptLootFrame(dt);
            float glow = game.StashGlow(0);
            Need(glow > 0.15f && glow <= 0.61f, $"stash glow when close and looking: {glow:0.00}");
            // The looting frame doesn't allocate.
            for (int i = 0; i < 60; i++) game.ScriptLootFrame(dt);
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 300; i++) game.ScriptLootFrame(dt);
            long alloc = GC.GetAllocatedBytesForCurrentThread() - before;
            Need(alloc == 0, $"looting allocated {alloc} bytes over 300 frames");
            long beforeTick = GC.GetAllocatedBytesForCurrentThread();
            Ticks(game, 120, dt);
            long tickAlloc = GC.GetAllocatedBytesForCurrentThread() - beforeTick;
            Need(game.ScriptLootWalkTo("stash0"), "lost the stash");
            int carried = s.CarriedValue;
            game.UseLootPrompt();
            Ticks(game, 2, dt);
            Need(s.CarriedValue == carried + room.Stashes[0].Amount && s.StashesFound > 0, "stash cash not carried");
            Debug.Log($"[NG Smoke] stash ok: {room.Stashes[0].Spot} glowed {glow:0.00} when looked at (0 when not), {Ui.Credits(room.Stashes[0].Amount)} found; looting frame 0 bytes over 300 frames, whole game tick inside {tickAlloc / 120} bytes/frame");
            game.ScriptLootWalkTo("exit");
            game.UseLootPrompt();
            Ticks(game, 5, dt);

            // Home: store it all, saved.
            var home = Homes.Spawn(HomeID.SafehouseRow, game.City.District).Position;
            game.City.Teleport(home, 0);
            Ticks(game, 20, dt);
            Need(game.LootPromptNow == Bootstrap.LootPrompt.StoreHome, $"no store prompt at home ({game.LootPromptNow})");
            int credits = p.Credits, saves = game.Session.Saves, cash = 0;
            foreach (var it in s.Carried) if (it.Kind == LootKind.CashBag) cash += it.Value;
            int items = s.Carried.Count;
            game.UseLootPrompt();
            Ticks(game, 3, dt);
            Need(s.Carried.Count == 0 && p.Credits == credits + cash && game.Session.Saves > saves, $"store: carried {s.Carried.Count}, credits {p.Credits - credits} vs {cash}, saved {game.Session.Saves > saves}");
            Need(game.LootUi.Open == LootPanels.Sheet.Home, "the stash sheet didn't open");
            game.LootUi.CloseSheet();
            Debug.Log($"[NG Smoke] keep it home ok: {items} carried items stored, {Ui.Credits(cash)} into the cash safe, saved");
        }

        // MARK: Carried loot lost on death

        static void Lost(Bootstrap game, float dt, PlayerProgress p)
        {
            var s = game.Loot9;
            s.Carried.Add(new LootItem(LootKind.Jewellery, "smoke.ring", "Emerald cocktail ring", 4_200));
            s.Carried.Add(new LootItem(LootKind.CashBag, "smoke.bag", "Cash", 900));
            int stored = s.Stored.Count, lost = s.LootLost;
            // Saved while carrying: none of it is in the save.
            game.Session.Save();
            var back = LootState.Of(SaveCodec.Decode(SaveCodec.Encode(p)));
            Need(back.Carried.Count == 0, "carried loot was saved");
            int events = game.LootLostEvents;
            game.LootLost(false);   // the combat side's OnKilled lands here
            Need(s.Carried.Count == 0 && s.LootLost == lost + 5_100 && s.Stored.Count == stored && game.LootLostEvents == events + 1, "carried loot not lost on death (or stored loot touched)");
            game.LootLost(false);
            Need(game.LootLostEvents == events + 1, "a second death report lost more");
            Debug.Log("[NG Smoke] lost on death ok: ¢5,100 carried gone, stored loot kept, carried never in the save");
        }

        // MARK: Phase 25: steal, sell one, keep one

        static int StealFrom(Bootstrap game, float dt, int mansion)
        {
            var a = StateAnchors.Get(AnchorKind.Mansion, mansion);
            game.Loot9.StashTaken.Remove("car." + a.Id);
            At(game, AnchorKind.Mansion, mansion, dt, 6, -10);
            Ticks(game, 70, dt);   // the slow tick parks the car
            int car = game.LootCarIndex(a.Id);
            Need(car >= 0, $"no car in the drive at {a.Name}");
            var v = game.City.Vehicles[car];
            game.City.Teleport(v.State.Position + new Vec2(0, -2.2 * Units.PointsPerMetre), Math.PI / 2);
            Ticks(game, 2, dt);
            for (int i = 0; i < 4 && game.City.CurrentVehicleIndex != car; i++) { game.ScriptEnterExit(); Ticks(game, 90, dt); }
            Need(game.City.CurrentVehicleIndex == car, "couldn't get into the mansion car");
            Need(game.Loot9.CarriedCar is StolenCar sc && sc.Index == car, "the stolen car isn't carried");
            // Drive it home (the smoke teleports), stopped.
            game.City.Teleport(Homes.Parking(HomeID.SafehouseRow, game.City.District), 0);
            game.City.CurrentVehicle.State.Velocity = Vec2.Zero;
            game.City.Pursuit.CalmDown();
            for (int w = 0; w < 6 && game.LootPromptNow != Bootstrap.LootPrompt.KeepSell; w++) Ticks(game, 20, dt);
            Need(game.LootPromptNow == Bootstrap.LootPrompt.KeepSell,
                 $"no keep-or-sell prompt at home ({game.LootPromptNow}; in car {game.City.CurrentVehicleIndex} vs carried {(game.Loot9.CarriedCar is StolenCar c9 ? c9.Index : -1)}, " +
                 $"home {LootRules.HomeAt(game.Session.Progress, game.City.PlayerPosition) != null}, speed {(game.City.CurrentVehicle != null ? game.City.CurrentVehicle.State.Speed : -1):0.0}, model {(game.City.CurrentVehicle != null ? game.City.CurrentVehicle.Model.ToString() : "-")})");
            game.UseLootPrompt();
            Ticks(game, 3, dt);
            Need(game.LootUi.Open == LootPanels.Sheet.KeepSell, "keep-or-sell sheet didn't open");
            return car;
        }

        static void Cars(Bootstrap game, float dt, PlayerProgress p, string shots)
        {
            var s = game.Loot9;
            StealFrom(game, dt, 0);
            var car = s.CarriedCar.Value;
            var q = CarDeals.QuoteFor(s.Seed, car.Model, car.Source);
            Need(q.Sell == q.Value * q.SellPct / 100 && q.Keep == q.Value * q.KeepPct / 100 && q.Keep > q.Sell, "quote maths");
            if (shots != null) File.WriteAllBytes(Path.Combine(shots, "mansion_supercar_keep_or_sell.png"), GrabUi(game));
            int before = p.Credits;
            var said = game.SellStolenCar();
            Ticks(game, 3, dt);
            Need(p.Credits == before + q.Sell && s.CarriedCar == null, $"sell: +{p.Credits - before} vs {q.Sell} ({said})");
            game.LootUi.CloseSheet();
            Debug.Log($"[NG Smoke] chop ok: {car.Model} worth {Ui.Credits(q.Value)} sold at {q.SellPct}% = {Ui.Credits(q.Sell)} (keep was {q.KeepPct}% = {Ui.Credits(q.Keep)})");

            int mansion = StateAnchors.Count(AnchorKind.Mansion) > 1 ? 1 : 0;
            while (p.Garage.Count >= GarageRules.SlotsFor(p)) GarageRules.Sell(p.Garage.Count - 1, p);
            StealFrom(game, dt, mansion);
            var car2 = s.CarriedCar.Value;
            var q2 = CarDeals.QuoteFor(s.Seed, car2.Model, car2.Source);
            p.Credits = q2.Keep + 1234;
            int garage = p.Garage.Count;
            said = game.KeepStolenCar();
            Need(p.Credits == 1234 && p.Garage.Count == garage + 1 && p.Garage[garage].Model == car2.Model && s.CarriedCar == null, $"keep: {said} (credits {p.Credits})");
            game.LootUi.CloseSheet();
            Debug.Log($"[NG Smoke] keep ok: {car2.Model} kept for {Ui.Credits(q2.Keep)} ({q2.KeepPct}% of {Ui.Credits(q2.Value)}), in the garage");
            p.Credits = 500_000;
            if (game.City.CurrentVehicle != null) { game.ScriptEnterExit(); Ticks(game, 70, dt); }
        }

        // MARK: Phase 26: junkyard, tow, rebuild

        static void Junkyard(Bootstrap game, float dt, PlayerProgress p)
        {
            var s = game.Loot9;
            At(game, AnchorKind.Junkyard, 0, dt);
            Need(game.LootPromptNow == Bootstrap.LootPrompt.Junkyard, $"no junkyard prompt ({game.LootPromptNow})");
            game.UseLootPrompt();
            Ticks(game, 2, dt);
            Need(game.LootUi.Open == LootPanels.Sheet.Junkyard, "junkyard sheet didn't open");
            while (s.Rebuilds.Count >= Junkyards.MaxProjects) s.Rebuilds.RemoveAt(0);
            WreckOffer w = default;
            bool found = false;
            foreach (var o in game.WrecksAt(0)) if (!Junkyards.Bought(s, o.Id)) { w = o; found = true; break; }
            Need(found, "every wreck already bought");
            int before = p.Credits;
            game.BuyWreck(w);
            Need(p.Credits == before - w.Price && Junkyards.Bought(s, w.Id), "wreck not bought");
            var err = game.StartTow(w.Id, 0);
            Need(err == null, "tow: " + err);
            Ticks(game, 10, dt);
            Need(game.City.CurrentVehicleIndex == game.TowTruckIndex && game.LootTow.Hooked && game.LootTow.Towed == game.TowWreckIndex, "not towing the wreck");
            // Drive home (teleport the truck; the wreck follows on the lift).
            game.City.Teleport(Homes.Parking(HomeID.SafehouseRow, game.City.District), 0);
            Ticks(game, 20, dt);
            var gap = (game.City.Vehicles[game.TowWreckIndex].State.Position - game.City.Vehicles[game.TowTruckIndex].State.Position).Length / Units.PointsPerMetre;
            Need(gap < 12, $"the wreck didn't follow the truck ({gap:0.0} m)");
            Need(game.LootPromptNow == Bootstrap.LootPrompt.TowDeliver, $"no drop-off prompt ({game.LootPromptNow})");
            game.UseLootPrompt();
            Ticks(game, 70, dt);
            RebuildProject proj = null;
            foreach (var r in s.Rebuilds) if (r.Id == w.Id) proj = r;
            Need(proj != null && proj.AtHome && game.TowWreckIndex < 0, "wreck not delivered home");
            for (int st = 0; st < 4; st++)
            {
                var stage = proj.Stage;
                var msg = game.StartRebuildStage(proj, false);
                Need(proj.Working, $"stage {stage} didn't start: {msg}");
                game.Session.AddPlaytime(Junkyards.StageSeconds[(int)stage] + 1);
                Ticks(game, 70, dt);
                Need(proj.Stage == stage + 1, $"stage {stage} didn't finish");
            }
            Need(proj.Stage == RebuildStage.Done, "rebuild not finished");
            int profit = Junkyards.Profit(proj);
            before = p.Credits;
            game.FinishRebuild(proj, false);
            Need(p.Credits == before + Junkyards.RebuiltValue(w.Model) && profit > 0, "rebuilt car not sold at its value");
            game.LootUi.CloseSheet();
            Debug.Log($"[NG Smoke] junkyard ok: {w.Model} wreck {Ui.Credits(w.Price)}, towed {gap:0.0} m behind, frame/engine/body/paint, sold for {Ui.Credits(Junkyards.RebuiltValue(w.Model))} (profit {Ui.Credits(profit)})");
        }

        // MARK: Phase 27: a watch mission, stored at home and saved

        static void Watch(Bootstrap game, float dt, PlayerProgress p)
        {
            var s = game.Loot9;
            var open = Watches.Open(s);
            Need(open.Count > 0, "no open watch mission");
            var w = open[0];
            var m = Watches.MissionFor(s, w);
            for (int guard = 0; guard < 8 && !Watches.Done(s, w); guard++)
            {
                int step = Watches.StepOf(s, w);
                var st = m.Steps[step];
                if (!st.Vault)
                {
                    At(game, st.Place, st.Index, dt, 0, -2);
                    Ticks(game, 20, dt);
                    Need(game.LootPromptNow == Bootstrap.LootPrompt.Hideout, $"no search prompt at {st.Place} {st.Index} ({game.LootPromptNow})");
                    game.UseLootPrompt();
                    Ticks(game, 2, dt);
                    Need(Watches.StepOf(s, w) == step + 1, "search didn't move the mission on");
                }
                else
                {
                    Enter(game, AnchorKind.Mansion, st.Index, dt);
                    Need(game.LootRoomNow.Vault != null, "no vault in the mansion");
                    // Rumours keep the code in the room (beside the vault); trails gave it piece by piece.
                    string code = game.LootRoomNow.VaultClueTexture != null ? ReadClue(game.LootRoomNow.Vault) : m.VaultSafe.Code;
                    if (game.LootRoomNow.VaultClueTexture != null) { Need(game.ScriptLootWalkTo("clue2"), "can't read the vault clue"); game.UseLootPrompt(); Need(game.LootUi.Open == LootPanels.Sheet.Clue, "vault clue didn't open"); game.LootUi.CloseSheet(); }
                    Need(game.ScriptLootWalkTo("vault"), "can't face the vault");
                    game.UseLootPrompt();
                    game.LootUi.ScriptType(code);
                    var r = game.LootUi.Enter();
                    Need(r == SafeTry.Opened, $"vault: {r} with {code}");
                    game.ScriptLootWalkTo("exit");
                    game.UseLootPrompt();
                    Ticks(game, 5, dt);
                }
            }
            Need(Watches.Done(s, w) && s.Carried.Exists(c => c.Kind == LootKind.Watch && c.Id == w.Id), "watch not found");
            game.City.Teleport(Homes.Spawn(HomeID.SafehouseRow, game.City.District).Position, 0);
            Ticks(game, 20, dt);
            game.UseLootPrompt();
            Ticks(game, 3, dt);
            game.LootUi.CloseSheet();
            Need(s.HasWatch(w.Id), "watch not stored");
            var saved = SaveCodec.Decode(SaveBridge.Read(SaveCodec.UnityProgressKey));
            Need(saved != null && LootState.Of(saved).HasWatch(w.Id), "the stored watch isn't in the save on disk");
            // Shown in the case at home.
            Need(game.EnterRoom(InteriorKind.Home, HomeID.SafehouseRow), "couldn't go inside");
            Ticks(game, 60, dt);
            var caseGo = game.HomeCaseObject;
            Need(caseGo != null && caseGo.activeInHierarchy && caseGo.transform.childCount >= 3, "no watch case at home");
            game.LeaveRoom();
            Ticks(game, 60, dt);
            Debug.Log($"[NG Smoke] watch ok: {m.Title} ({w.Mission}, {m.Steps.Count} steps), {w.FullName} worth {Ui.Credits(w.Value)} stored, saved and in the case");
        }

        // MARK: Phase 24: a side job

        static void Side(Bootstrap game, float dt, PlayerProgress p)
        {
            var board = game.SideBoardNow();
            SideJob job = null;
            foreach (var j in board) if (j.Kind != SideKind.RaceWager) { job = j; break; }
            job ??= board[0];
            p.Credits = Math.Max(p.Credits, job.Wager + 10);
            int before = p.Credits;
            int expect = job.Payout - job.Wager;   // the stake comes off at the start, doubled back on a win
            bool car = false;
            foreach (var l in job.Legs) car |= l.InVehicle;
            if (car && game.City.CurrentVehicle == null) { game.ScriptDriveOwnCar(); Ticks(game, 5, dt); }
            var said = game.AcceptSideJob(job);
            Need(game.SideJobNow == job, "side job not accepted: " + said);
            for (int guard = 0; guard < 8 && game.SideJobNow != null; guard++)
            {
                game.City.Teleport(job.Current.At, 0);
                if (game.City.CurrentVehicle != null) game.City.CurrentVehicle.State.Velocity = Vec2.Zero;
                Ticks(game, 20, dt);
                if (game.SideJobNow != null && job.NeedsAction)
                {
                    Need(game.LootPromptNow == Bootstrap.LootPrompt.SideAct, $"no {job.Current.Action} prompt ({game.LootPromptNow})");
                    game.UseLootPrompt();
                    Ticks(game, 3, dt);
                }
            }
            Need(game.SideJobNow == null && job.Finished, $"side job didn't finish ({job.FailReason})");
            int paid = p.Credits - before;
            // Other income (a business tick, a tip) can land during the run, so the job must pay at least its fee.
            Need(paid >= expect && paid <= expect + 2000, $"side job paid {paid}, expected {expect}");
            Debug.Log($"[NG Smoke] side job ok: {job.Kind} \"{job.Title}\" for {job.Client}, paid {Ui.Credits(paid)}");
            if (game.City.CurrentVehicle != null) { game.ScriptEnterExit(); Ticks(game, 70, dt); }
        }

        static void FreePlay(Bootstrap game)
        {
            foreach (var def in ChapterTwo.All) Need(game.Missions.WhyNot(def) == null, "a chapter job is still gated: " + def.Title);
            foreach (var def in Missions.All) Need(game.Missions.WhyNot(def) == null, "a story job is still gated: " + def.Title);
            Need(HelpHub.Topics.Count > 0 && HelpHub.Search("keep it home", null).Count > 0, "free-play help missing");
            Debug.Log("[NG Smoke] free play ok: every story and chapter job open as an optional job, the loot loop in Help");
        }

        // MARK: UI capture (the overlay canvases drawn into the camera's frame)

        static byte[] GrabUi(Bootstrap game)
        {
            var cam = game.Camera.Cam;
            const int W = 1600, H = 740;
            var canvases = new List<(Canvas c, RenderMode mode, Camera wc, float plane)>();
            foreach (var c in UnityEngine.Object.FindObjectsByType<Canvas>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
                if (c.isRootCanvas && c.renderMode == RenderMode.ScreenSpaceOverlay) canvases.Add((c, c.renderMode, c.worldCamera, c.planeDistance));
            var rt = new RenderTexture(W, H, 24, RenderTextureFormat.ARGB32) { antiAliasing = 4 };
            var old = cam.targetTexture;
            cam.targetTexture = rt;
            try
            {
                foreach (var (c, _, _, _) in canvases)
                {
                    c.renderMode = RenderMode.ScreenSpaceCamera;
                    c.worldCamera = cam;
                    c.planeDistance = cam.nearClipPlane + 0.02f + (32000 - c.sortingOrder) * 1e-6f;
                }
                Canvas.ForceUpdateCanvases();
                foreach (var smr in UnityEngine.Object.FindObjectsByType<SkinnedMeshRenderer>(FindObjectsSortMode.None)) smr.forceMatrixRecalculationPerRender = true;
                cam.Render();
                cam.Render();
                RenderTexture.active = rt;
                var tex = new Texture2D(W, H, TextureFormat.RGB24, false);
                tex.ReadPixels(new UnityEngine.Rect(0, 0, W, H), 0, 0);
                tex.Apply();
                RenderTexture.active = null;
                var png = tex.EncodeToPNG();
                UnityEngine.Object.DestroyImmediate(tex);
                return png;
            }
            finally
            {
                cam.targetTexture = old;
                foreach (var (c, mode, wc, plane) in canvases) { c.renderMode = mode; c.worldCamera = wc; c.planeDistance = plane; }
                Canvas.ForceUpdateCanvases();
                rt.Release();
            }
        }
    }
}
#endif
