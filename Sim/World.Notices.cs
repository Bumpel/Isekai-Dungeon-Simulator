namespace IsekaiSim;

/// <summary>The last column of the paper: things to sell, things lost, and people who want to say something without saying it to somebody.</summary>
public sealed partial class World
{
    /// <summary>Those that can stand in the paper at any time.</summary>
    private static readonly string[] SmallAds =
    [
        "Wanted: somebody to carry a ladder. No questions, please.", "For sale: one left boot, hardly used. The right one is still on floor two.", "Lost: a wedding ring, near a slime. Reward for the ring, not for the slime.",
        "Room to let. Quiet house. The noise from below is included.", "Sword lessons for beginners. First hour free. Bring your own bandages.", "Found: a key. If you know which door it opens, please do not come.",
        "The innkeeper asks guests to stop feeding the mimic. It is a wardrobe.", "Will trade a cursed necklace for a slightly less cursed one.", "Looking for a healer. Urgent. Third time this week.", "Moss soup every day. On holidays: more moss.",
        "Whoever took the soup pot: we know that you are a goblin. Bring it back.", "Old maps bought and sold. No promises about the stairs.",
        "Violin for sale. Reason: neighbours.", "Violins bought, any number. The buyer would like to stay unknown.", "Lost between floor one and floor two: my courage. Small reward.", "Rope for sale, eleven metres. It used to be twelve.",
        "Somebody has left an umbrella at the temple. It is the only one in town. We are curious.", "Ladder found. Whoever misses one should look up, and wave.", "Partner wanted for quiet card games. The last one turned out to be a suit of armour.",
        "Translations from Goblin. Curses are paid by length.", "Torches, second hand. The first half is gone.", "Reading glasses found on the third step. The owner must have gone on without seeing it.",
        "Shield for sale, with a hole. The hole is new.", "The choir is looking for a deep voice. The one we have comes from the well, and it does not keep time.", "Will exchange one healing potion for two. Urgent.",
        "To whoever knocks at my door at night and is not there: come in for once. There is tea.", "Dancing at the inn. Boots stay outside, weapons go to the cloakroom, and the cloakroom has a guard.", "Clock repaired. It runs now. We are looking for it.",
        "Found: a map with a cross on it. Dug. Found: another map.", "Warm socks, a set of three. The customer has not come back.", "Chairs mended. We do not ask about the bite marks.", "The bucket of the well is gone. The well is still there.",
        "Night watch wanted. Must not be afraid of the dark, or must be able to hide it.", "For sale: a large chest, very friendly. Only to a household without children.", "To the stranger who held the door for me: thank you. What was behind me is gone now.",
        "Candles, almost straight.", "Good advice, two coins. Better advice is free, but you will not like it.", "The barber has new knives. Regular guests will notice.", "Large house without a cellar wanted, in exchange for a small one with a cellar. The cellar is the reason.",
        "Whoever has the other half of this map: let us talk, on neutral ground, by daylight.", "Helmet for sale. Fits everybody once.", "Have you seen this cat? If so, do not turn round.", "Stone found that is always warm. Will exchange for one that is always cold, or for a pan.",
        "Beginner looks for beginners. We could be careful together.", "I take back what I said on the market. The turnip may stand by it, if it likes.", "Last week I found a purse and asked aloud whose it was. It belonged to nineteen people.",
        "Bow for sale, with six arrows. The seventh can be seen in the door of the inn.", "The laundry asks guests from down there to empty their pockets first. All of them. Also what is asleep.", "Wanted: a long spoon.",
        "Bottles bought. The small voice inside must have left before.", "Ghost stories every fifth evening behind the temple. The first row is always taken, even when it is empty.",
    ];

    /// <summary>Three notices, and at least one of them because of something that really happened, if there was anything.</summary>
    private List<string> Notices(Town t, long since, NewsPage? before, Rng dice, HashSet<int> recent, NewsPage page)
    {
        var found = new List<(double Weight, string Text, int Mark)>();
        void Add(double weight, bool when, string text, params object[] about)
        {
            if (when && !recent.Contains(Mark(text))) found.Add((weight, about.Length > 0 ? string.Format(text, about).Capital() : text, Mark(text)));
        }
        TownEvent? Lately(string kind) { var all = _events.Where(e => e.Kind == kind && e.Tick > since).ToList(); return all.Count == 0 ? null : dice.Pick(all); }

        // The dead leave things behind.
        var lost = _departed.Where(d => d.Tick > since && d.Fallen).ToList();
        if (lost.Count > 0)
        {
            string name = dice.Pick(lost).Name, inn = t.Buildings.Find(b => b.Kind == "inn") is { } i ? NameOf(i) : "the inn";
            Add(2, true, "For sale: the second pair of boots of {0}. Hardly worn. They were being saved.", name);
            Add(2, true, "To let: the bed of {0} at {1}. The guest beside it asks for somebody who snores in the same way.", name, inn);
            Add(2, true, "The bill of {0} has been paid. The innkeeper does not want to say by whom.", name);
            Add(1.5, true, "Whoever has lent {0} a tent is asked to be patient.", name);
            Add(1.5, true, "Found: a coat with the name {0} in the collar. It hangs beside the door of the inn, just in case.", name);
            Add(1.5, true, "From the belongings of {0}: a lucky charm. It has never been used, says the seller. That may have been the trouble, says the smith.", name);
            Add(1, lost.Count > 4, "The guild is looking for a second person to write letters to families. A good hand is needed, and a steady one.");
        }
        var buried = _departed.Where(d => d.Tick > since && !d.Fallen).ToList();
        if (buried.Count > 0)
        {
            string name = dice.Pick(buried).Name;
            Add(2, true, "The family of {0} thanks everybody for the cake. It is enough cake now.", name);
            Add(2, true, "{0} has left behind a cupboard that cannot be opened. Whoever manages it may keep what is inside, within reason.", name);
            Add(2, true, "From the house of {0}: eleven chairs. The family had not known either.", name);
            Add(1.5, true, "Whoever has borrowed something from {0} may keep it. That was the last wish, and there is a list.", name);
        }
        // The living do too.
        if (Lately("wedding") is { } wed)
        {
            Add(2, true, "{0} and {1} have married and have two of everything now. To give away: a table, a kettle and a clock from an aunt.", First(wed.A), wed.B);
            Add(2, true, "Lost at the wedding of {0} and {1}: a voice. Found there: a shoe.", First(wed.A), First(wed.B));
            Add(1.5, true, "{0} and {1} say thank you for the presents. Whoever gave them the egg is asked to come by. It has moved.", First(wed.A), First(wed.B));
        }
        if (Lately("love") is { } love) Add(1.5, true, "To the person who sings under the window of {0}: it is the wrong window. But please go on.", First(love.B));
        if (Lately("birth") is { } birth)
        {
            Add(2, true, "{0} is here. The parents ask that nobody rings the bell before noon.", First(birth.A));
            Add(2, true, "Wanted: somebody who can hold {0} for an hour. Experience with eels is useful.", First(birth.A));
            Add(1.5, true, "{0} and {1} are looking for a cradle, and later, they are told, for a fence.", First(birth.B), First(birth.C));
        }
        if (Lately("old name") is { } again) Add(3, true, "There is a {0} in our street again. We had missed calling it, say the neighbours.", First(again.A));
        if (Lately("quarrel") is { } feud)
        {
            Add(2.5, true, "{0} and {1} are not talking to each other at the moment. Messages can be left at the well.", First(feud.A), First(feud.B));
            Add(2.5, true, "I am not sorry about {1}. Greetings, {0}.", feud.A, feud.C);
            Add(1.5, true, "Witness wanted who remembers how it really was with {1}. {0} pays for the beer.", feud.A, feud.C);
        }
        if (Lately("peace") is { } peace) Add(2.5, true, "{0} and {1} are talking to each other again. The street says thank you.", First(peace.A), First(peace.B));
        if (Lately("signs up") is { } joins)
        {
            Add(2.5, true, "{0} has joined the guild and gives away: a hoe, three shirts and a good night's sleep.", joins.A);
            Add(2, true, "{0} is looking for a sword, for a small price, and for somebody who shows which end.", joins.A);
        }
        if (Lately("handed over") is { } heir) Add(2.5, true, "{0} has given up the work, and {1} is {2} now. Customers are asked to stop comparing.", First(heir.A), First(heir.B), A(heir.C));
        if (Lately("known") is { } famous) Add(2, true, "People say \"{0}, {1}\". {0} would like to know who began it.", First(famous.A), famous.B);
        if (Lately("waits") != null) Add(2.5, true, "The guards ask that nobody takes the chair beside the stairs. It is needed in the evening.");
        if (Lately("fire") is { } fire) Add(3, fire.A != "", "The {0} family is looking for a bed, a pot and a roof. We would take them in the other order.", fire.A);
        if (Lately("storm") is { } storm)
        {
            Add(3, true, "Found after the day of the monsters: a tail. The owner may fetch it, by daylight.");
            Add(3, true, "Doors, bolts, beams: all sold. The carpenters ask for patience, and for quieter knocking.");
            Add(2, storm.A == "0", "Whoever still sits in our cellar since the day of the monsters may come up. It is over, and the jam is finished.");
        }
        // The place.
        if (t.Buildings.Where(b => b.Kind != "house" && b.Built > since && b.State == BuildingState.Standing).FirstOrDefault() is { } fresh) Add(4, true, "The {0} is open. The door sticks a little. It will learn.", DefOf(fresh)?.Name.ToLowerInvariant() ?? fresh.Kind);
        if (t.Buildings.Where(b => b.Kind == "house" && b.Family != "" && b.State == BuildingState.Standing && b.Changed > since).FirstOrDefault() is { } house) Add(2, true, "The {0} family has moved in and is looking for somebody who can explain the noises. The long ones.", house.Family);
        if (t.Buildings.Find(b => b is { Kind: "house", State: BuildingState.Empty }) is { } empty) Add(1.5, empty.Family != "", "To let: the old {0} house. The windows are boarded up, with great care.", empty.Family);
        if (t.Buildings.Find(b => b is { Kind: "house", State: BuildingState.Ruin, Burnt: false }) is { } ruin) Add(1.5, ruin.Family != "", "To let: the old {0} house. Dry, apart from the middle.", ruin.Family);
        if (t.Buildings.Find(b => b.Kind == "house" && b.State == BuildingState.Site) != null) Add(1, true, "The carpenters are building. Whoever wants to give advice may do so in the evening, when they are gone.");
        if (t.Things.Find(o => o.Kind == "statue_hero" && o.Text != "") is { } stone) Add(1.5, true, "Please do not hang coats on {0}. It is a statue, and it was a person.", stone.Text.Split(',')[0]);
        Add(1, t.Wall == 1, "Helpers wanted for the palisade. Bring a hammer, or a post.");
        Add(1, t.Wall == 2, "Whoever has a stone from the city wall at home: we can see where it is missing.");
        Add(1, t.Things.Exists(o => o.Kind == "fountain"), "The coins in the fountain belong to the town. The frog belongs to itself.");
        Add(1.5, t.Buildings.Exists(b => b.Kind == "school" && b.Usable), "The school is looking for books in which everybody comes home. One is enough.");
        if (t.Animals.Where(a => a.Kind == "dog").ToList() is { Count: > 0 } dogs) Add(1.5, true, "Lost: {0}, a dog. Found: {0}, a dog. Please take no notice of this.", dogs[dice.Next(dogs.Count)].Name);
        if (t.Animals.Where(a => a.Kind == "cat").ToList() is { Count: > 0 } cats) Add(1.5, true, "{0}, a cat, lives with us now. It was not our decision. Greetings to the household before.", cats[dice.Next(cats.Count)].Name);
        // Places down there that somebody has found and told about.
        var places = Places.Where(p => p.FoundBy != "").ToList();
        if (places.Count > 0)
        {
            var p = places.Find(p => p.FoundTick > since) ?? dice.Pick(places);
            double w = p.FoundTick > since ? 5 : 1;
            int floor = FloorNumber(FloorOf(p.Y));
            Add(w, true, "Walks to {0} on floor {1}. We meet at the stairs. Not for people who have plans for afterwards.", p.Name, floor);
            Add(w, Creatures.Exists(c => c.Alive && c.FullName == p.FoundBy), "{0} has found {1}, and is asked by the guild to draw it once more, this time with the way.", p.FoundBy, p.Name);
            Add(w, true, "Lost near {0}, floor {1}: my sense of direction. If you find it, tell it that I am home.", p.Name, floor);
            if (places.Find(p => p.Def.Rule == PlaceRule.Mirror) is { } mirror) Add(2, true, "After a visit to {0} I would like to change my reflection back. This one is better at everything.", mirror.Name);
            if (places.Find(p => p.Def.Rule == PlaceRule.Spring) is { } spring) Add(1.5, true, "Towels for hire, for {0} on floor {1}. The deposit is for the towel. You are your own affair.", spring.Name, FloorNumber(FloorOf(spring.Y)));
            if (places.Find(p => p.Def.Rule == PlaceRule.Library) is { } library) Add(2, true, "Wanted: the second volume of a book from {0}. The first one ends in the middle of my name.", library.Name);
            if (places.Find(p => p.Def.Rule == PlaceRule.Forge) is { } forge) Add(1.5, true, "The smith would like to say that {0} on floor {1} is not a branch of the smithy.", forge.Name, FloorNumber(FloorOf(forge.Y)));
            if (places.Find(p => p.Def.Id == "stone_maze") is { } maze) Add(2, true, "Whoever is still in {0}: the others have gone home.", maze.Name);
            if (places.Find(p => p.Def.Rule == PlaceRule.Door) is { } door) Add(2, true, "Somebody has gone in through {0} on floor {1} and come out somewhere else. That is all we know. It is still being told at the inn.", door.Name, FloorNumber(FloorOf(door.Y)));
        }
        // What lies over the floors.
        foreach (var m in Moods.Where(m => FloorNumber(m.Floor) <= t.DeepestKnown + 1).Take(3))
            Add(3, m.Def.Id is "glow_bloom" or "long_dark" or "red_hours" or "cold_breath" or "spore_fog" or "stone_unrest" or "soft_days" or "washed_up" or "restless_night" or "small_flood" or "good_smell" or "hush" or "long_echo", m.Def.Id switch
            {
                "glow_bloom" => "For sale: rabbits. To give away: rabbits. It is because of floor {0}.",
                "long_dark" => "On floor {0} the walls have gone out. Candles, two for each customer, and please no pushing.",
                "red_hours" => "Members of the guild who come home from floor {0} are asked to count to ten before they enter the inn.",
                "cold_breath" => "It is freezing on floor {0}. Blankets for hire. Those that growl are not blankets.",
                "spore_fog" => "Whoever comes back from floor {0} and has something growing behind the ear: the temple is open all night.",
                "stone_unrest" => "All maps of floor {0} at half price. The other half has moved.",
                "soft_days" => "On floor {0} nobody is hunting anybody at the moment. Members of the guild are asked not to begin with it.",
                "washed_up" => "Things are lying around on floor {0}. Whoever finds a green hat there: it is mine, it was a present, and I do not want to know.",
                "restless_night" => "If somebody who is buried knocks tonight, please send them back to floor {0}. They only have the wrong door.",
                "small_flood" => "Boat for sale, for use on floor {0}. Floats, as far as one could test it on the square.",
                "good_smell" => "Whatever is being cooked on floor {0}: the inn would like to have the recipe, and nobody who goes there to ask.",
                "hush" => "On floor {0} one cannot hear oneself. Lessons in waving, every evening behind the guild.",
                _ => "Whoever has shouted \"hello\" on floor {0}: the answer has arrived. It can be collected at the stairs.",
            }, FloorNumber(m.Floor));
        Add(3, WaveStrength > 0, "Please do not sing along with the well.");
        Add(2, WaveStrength <= 0 && WaveEnd > since && WaveEnd > 0, "The water may be drunk again. Whoever has been glowing since is asked to come to the temple, after dark, so that we find you.");
        if (t.Protected.Keys.Order(StringComparer.Ordinal).ToList() is { Count: > 0 } spared) Add(2, true, "The guild says it once more: {0} must not be hunted at the moment. This does not apply in the other direction.", spared[dice.Next(spared.Count)].Plural());
        if (t.Pawns.Count > 0 && t.Pawns[dice.Next(t.Pawns.Count)] is var pawn && Content.Skills.Find(s => s.Id == pawn.Skill) is { } skill) Add(2, Creatures.Exists(c => c.Id == pawn.Owner), "In the pawnshop: {0}, level {1}. The owner is still attached to it and stands in front of the window.", skill.Name, pawn.Level);
        if (t.Quests.Where(q => q.TakenBy == null).ToList() is { Count: > 0 } open && open[dice.Next(open.Count)] is var quest) Add(1.5, true, "Still on the board: \"{0}\". {1} gold. We have hung a small lamp above it.", quest.Text, $"{quest.Reward:0}");
        if (t.Dish is { } dish)
        {
            Add(2, true, "The recipe of \"{0}\" is no secret. The cook only does not want to be there when you read it.", dish.Name);
            Add(1.5, dish.Eaten > 30, "\"{0}\" has been eaten {1} times. The {2} down there have been told nothing.", dish.Name, dish.Eaten, dish.Lineage.Plural());
        }
        int chests = before == null ? 0 : ChestsOpened - before.Chests, quests = before == null ? 0 : t.QuestsDone - before.Quests;
        Add(2, chests >= 4, "{0} chests have been opened since our last issue. The guild thanks everybody who knocked first.", chests);
        Add(1.5, quests >= 4, "{0} quests done in ten days. The guild has run out of stamps.", quests);
        Add(2, t.SmithTier >= 3, "The smith is {0} now. Pieces from earlier times will not be exchanged.", A(t.SmithTitle));
        Add(1.5, t.DeepestKnown >= 4, "Whoever has been on floor {0} and remembers it is asked to come to the guild. Whoever does not remember it, too.", t.DeepestKnown);
        Add(1.5, t.RenownLevel >= 2, "Rooms for guests from the capital. With a view of the hole: two coins more. Without: four.");
        if (Shops.Find(s => s.Keeper.Alive && FloorNumber(FloorOf(s.Y)) <= t.DeepestKnown) is { } stall) Add(2, true, "The merchant of {0} finds it important to say that {1} on floor {2} gives no receipts.", t.Name, stall.Keeper.Name, FloorNumber(FloorOf(stall.Y)));
        Add(1.5, t.Known.ContainsKey("ant") && Colonies.Exists(c => !c.Ended), "Whoever has sold the ants a map: do not do it again.");
        Add(2, CrownHolder != null, "If somebody offers you a heavy black crown for little money: the price is not the problem.");
        Add(1.5, Creatures.Exists(c => c.Alive && c.Species.Lives > 1), "The cat from down there belongs to nobody. It has asked us to say so, or at least it sat on this line.");
        Add(1.5, t.Known.ContainsKey("angel"), "At the post there is a letter without a sender. It says: soon. Whoever is waiting for it may fetch it.");
        Add(1.5, t.Known.ContainsKey("demon"), "Contracts read aloud, the small part at the bottom too. House of Runes, second door.");
        if (Creatures.Find(c => c.Alive && c.Species.Undead && c.InLife?.Lineage == "people" && c.Name.StartsWith("Risen ", StringComparison.Ordinal)) is { } risen) Add(2, true, "{0} has been seen on floor {1}. The family asks people not to wave.", risen.Name[6..], FloorNumber(FloorOf(risen.Y)));
        if (Creatures.Find(c => c.Alive && c.Person != null && c.Mask == null && c.Species.Lineage is not ("people" or "hollow")) is { } member) Add(2, true, "{0} from the guild is asked to use the door. The chimney is only for smoke.", member.Name);
        if (NextFeast is { } next && next.Days is > 0 and <= 10 && next.Def.Soon.Count > 0) Add(2.2, true, dice.Pick(next.Def.Soon));
        // The time of the year, and the people of the street.
        Add(1.2, Season == 3, "The snowman in front of the guild wears a real helmet. The owner is asked to come before the thaw, for both their sakes.");
        Add(1.2, Season == 3, "Whoever has found a glove in the snow: the hand is still here.");
        Add(1.2, Season == 0, "Seeds for sale. We do not know of what. That is why they are cheap.");
        Add(1.2, Season == 1, "It is cool in the temple. The priest asks that people now and then look to the front.");
        Add(1.2, Season == 2, "Apples to give away. Please. There is no end to them.");
        if (t.Folk.Where(c => c.Adult && !c.Person!.Leaves).ToList() is { Count: > 2 } folk)
        {
            var (one, other) = (dice.Pick(folk), dice.Pick(folk));
            Add(1.3, true, "{0} would like to say that it was a completely different goat.", one.Name);
            Add(1.3, one != other, "{0} has a ladder that belongs to {1}. {1} has one that belongs to {0}. Both would like to leave it at that.", First(one), First(other));
            Add(1.3, true, "{0} has baked a cake and does not remember why. Whoever has a birthday may come by.", one.Name);
            Add(1.3, true, "Whoever finds a list with eleven points: it belongs to {0}, and the ninth is not what it looks like.", one.Name);
        }
        MoreNotices(t, Lately, Add);
        foreach (string ad in SmallAds) Add(0.55, true, ad);
        // Two that have to do with this week, if there are any, and one for every week.
        var chosen = new List<string>();
        for (int i = 0; i < 3 && found.Count > 0; i++)
        {
            var from = i == 0 ? found.Where(f => f.Weight >= 2).ToList() : found;
            if (from.Count == 0) from = found;
            double roll = dice.NextDouble() * from.Sum(f => f.Weight);
            var one = from[^1];
            foreach (var f in from) if ((roll -= f.Weight) < 0) { one = f; break; }
            found.Remove(one);
            chosen.Add(one.Text);
            page.Used.Add(one.Mark);
        }
        return chosen;
    }
}
