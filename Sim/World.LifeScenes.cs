namespace IsekaiSim;

/// <summary>
/// The small stories of an ordinary year. Each is only told if it can be true today: the dog lives in that house, the field is there, the
/// material is scarce. Nobody is told the same one twice.
/// </summary>
public sealed partial class World
{
    private void SmallStory(Town t, Creature c, LifeNotes n, Rng dice)
    {
        var (p, plan, home, age) = (c.Person!, t.Plan!, c.Person!.Home, YearsOld(c));
        var found = new List<(double Weight, string Text, int Mark)>();
        void Add(double weight, bool when, string text)
        {
            if (when && !n.Told.Contains(Mark(text))) found.Add((weight, text, Mark(text)));
        }
        // {0} and {1} are filled in here, so that a story counts as told whoever it was about.
        void With(double weight, bool when, string text, string a, string b = "")
        {
            if (when && !n.Told.Contains(Mark(text))) found.Add((weight, string.Format(text, a, b), Mark(text)));
        }

        var dog = t.Animals.Find(a => a.Kind == "dog" && a.Home != null && a.Home == home);
        var cat = t.Animals.Find(a => a.Kind == "cat" && a.Home != null && a.Home == home);
        bool chickens = t.Animals.Exists(a => a.Kind == "chicken" && a.Home != null && a.Home == home);
        var statue = t.Things.Find(o => o.Kind == "statue_hero");
        bool water = plan.Water.Count > 12, winter = Season == 3, spring = Season == 0, summer = Season == 1, autumn = Season == 2;
        string friend = n.Friend != 0 && n.QuarrelSince == 0 ? First(n.FriendName) : "", town = t.Name;
        var family = home == null ? [] : Residents(t, home).Where(o => o != c && o.Alive).OrderBy(o => o.Id).ToList();
        var parent = family.Find(o => o.Id == c.MotherId || o.Id == c.FatherId);
        var kid = family.Where(o => !o.Adult && (o.MotherId == c.Id || o.FatherId == c.Id)).MinBy(o => (o.Id * 7 + (int)(TickCount / Def.TicksPerDay)) % 11);
        string mate = p.Spouse is { Alive: true } s ? First(s) : "";
        Creature? Official(string job) => Creatures.Find(o => o.Alive && o.Person?.Job == job && o != c);
        var known = t.Known.Keys.Where(k => k is "rat" or "goblin" or "wolf" or "slime" or "spider" or "boar" or "ant" or "bear" or "orc" or "bat").ToList();

        if (!c.Adult)
        {
            Add(1, age < 12, "Threw a stone down the stairs and counted. It is still falling, as far as anybody knows");
            Add(1, age < 9, "Asked how deep the hole is. Was told: that depends on who is asking");
            Add(1, age < 10, "Lost a tooth, and put it on the first step for whoever needs one down there");
            Add(1, age is >= 5 and < 12, "Counted all the steps down to where the guards say stop. There are nineteen");
            Add(1, age >= 11, "Is allowed to stay up until the lamps are lit, and falls asleep before");
            Add(1, age >= 10, "Has grown so fast this year that the trousers are being discussed at dinner");
            Add(1, age >= 12, "Carved a name into the bench on the square. It was their own, which made things easy for the guards");
            Add(1, age is >= 6 and < 13, "Sold bandages to a party that was going down. Sold more to the same party when it came up");
            Add(1, age is >= 7 and < 14, "Found a coin in front of the inn and has already spent it three times, in thought");
            Add(1, age < 8, "Has an invisible friend. It is small, and it does not like stairs");
            Add(1, age is >= 5 and < 13, "Dug a dungeon behind the house. It has one floor, one room and one very annoyed beetle");
            Add(1, age is >= 6 and < 14, "Was the monster in every game this week. Has asked to be the healer once");
            Add(0.7, spring, "Brought home a frog. It has been given its freedom, by common request");
            Add(1, summer, "Slept outside for a night. Heard the dungeon, or an owl");
            Add(1, autumn, "Has eaten so many apples that there is a new rule about apples");
            Add(1.5, winter, "The snowman on the square had a sword. The guild has asked for it back");
            Add(1, winter, "Slid down the street on a shield that somebody will be looking for");
            const string letter = "Wrote a letter to the dungeon and threw it down the stairs. Is waiting for an answer";
            Add(1.2, age is >= 6 and < 14, letter);
            Add(4, n.Told.Contains(Mark(letter)) && DaysSince(n.LastEntry) > 15, "There was something on the top step this morning: a letter, opened, and folded again with great care");
            Add(1, age is >= 5 and < 13, "Has found out that the echo on the stairs answers in another voice");
            Add(1, age is >= 6 and < 14, "Sold the same frog to two people. It was a good frog");
            Add(1, age < 11, "Asked the priest who looks when the One Who Looks is asleep");
            Add(1, age >= 6, "Stood on one leg until dusk, because of a bet. Has won a button");
            Add(1, true, "Ran through the whole town with the news. It was from yesterday");
            Add(1, age >= 7, "Can whistle now. The dogs know it, and are tired");
            Add(1, age is >= 8 and < 15, "Has cut their own hair. It will be a long summer, whatever the season");
            Add(1, water, "Fell into the water and said that it had been planned");
            Add(1, water && age >= 7, "Caught a fish with both hands and let it go, because of how it looked");
            Add(1, chickens, "Knows all the chickens by name. The chickens are not told when it is Sunday");
            With(1.5, dog != null, "Has taught {0} to sit. {0} has taught them to share", dog?.Name ?? "");
            With(1, dog != null, "Hid behind the shed for an hour. {0} sat in front of it the whole time and wagged", dog?.Name ?? "");
            With(1.2, cat != null, "Has been scratched by {0}, and says that {0} did not mean it", cat?.Name ?? "");
            With(1.5, statue != null && Creatures.Exists(o => o.Person?.Job == "guard") | t.Folk.Exists(o => o.Person!.Job == "guard"), "Climbed the statue of {0} and was taken down by a guard. The guard had to think about the way for a while", statue?.Text.Split(',')[0] ?? "");
            Add(1, t.Graves.Count >= 8 && age >= 5, "Has learned to read on the gravestones. Can write \"beloved\" and \"floor\"");
            With(1.5, known.Count > 0, "Drew {0} on the door of the temple. It was a good one, so it was left there until the rain", known.Count > 0 ? A(dice.Pick(known)) : "");
            With(1, known.Contains("goblin"), "Played goblins and guild with the others. Everybody wanted to be a goblin, because of the running{0}", "");
            With(1, parent != null, "Asked {0} what is under the last stair. {0} said: more stairs", parent != null ? First(parent) : "");
            With(1, parent is { Person.Job: "baker" or "farmer" or "carpenter" or "trader" or "smith" }, "Was allowed to help {0} at work. Has helped so much that it took until evening", parent != null ? First(parent) : "");
            With(1.3, t.Buildings.Exists(b => b.Kind == "school" && b.Usable) && age >= 6, "Got full marks at school for a list of things that look like a chest and are none{0}", "");
            With(1, t.Buildings.Exists(b => b.Kind == "bakery" && b.Usable), "Fetched the bread and came home with most of it{0}", "");
            With(1.5, friend != "", "Built a raft with {0}. It carried one of them, for a moment", friend);
            With(1.2, friend != "", "Has a secret sign with {0}. It means \"look out\", or \"cake\"", friend);
            With(1, n.HeroName != "" && n.Hero != 0, "Walks a little like {0} now, one shoulder forward. It is because of the bandage, but it looks brave", First(n.HeroName));
            With(1, family.Exists(o => !o.Adult && o.BirthTick < c.BirthTick), "Has inherited the boots of {0}. They know the way to the forest by themselves", family.Where(o => !o.Adult && o.BirthTick < c.BirthTick).Select(First).FirstOrDefault() ?? "");
            With(1, t.RenownLevel >= 1, "Met somebody from the capital who had come only to look at the hole. Offered to show it, for one coin{0}", "");
        }
        else if (p.Job == "elder")
        {
            Add(1, true, "Tells the story of the first winter again. It has become colder over the years");
            Add(1, true, "Sat on the square and corrected the pigeons");
            Add(1, true, "Has given away the good coat, and then asked for it back, for one more winter");
            Add(1, true, "Has written down who gets what. Everybody gets a chair");
            Add(1, true, "Took an afternoon to cross the square. Everybody had a question, or was asked one");
            Add(1, true, "Has fallen asleep in the temple and was not woken. It counts as praying");
            Add(1, true, "Has been right about the weather, and has mentioned it in every house");
            Add(1, true, "Showed the young ones how it used to be done. The wall has to be built again");
            Add(1, true, "Sorted the buttons by size, and then by who had worn them");
            Add(1, true, "Asked at the inn for the seat at the window, and was told that it has been theirs for years");
            Add(1, true, "Has greeted a stranger by the name of somebody else. They both liked that somebody better");
            Add(1, age > 50, "Has begun to give things away. The neighbours have begun to bring them back at night");
            Add(1, summer, "Sat in the sun until it had gone round the house");
            Add(1, winter, "Can tell from the left knee when it will snow. The farmers ask the knee");
            Add(1, winter, "Has knitted a scarf for a grave, and one for the priest, who had looked at the first one for too long");
            Add(1.5, t.Graves.Count >= 6, "Visits the graveyard in the afternoon. Knows more people there now than on the market");
            Add(1, t.Graves.Count >= 6, "Has picked a place in the graveyard, near the wall, out of the wind. There is no hurry");
            With(1.5, friend != "", "Played a game of stones with {0}. It has lasted since spring", friend);
            With(1, friend != "", "Sat on the bench with {0} the whole evening. They said four sentences. Two were about the bench", friend);
            With(1.5, kid == null && family.Exists(o => !o.Adult), "Has taught {0} to whistle. The house regrets it", family.Where(o => !o.Adult).Select(First).FirstOrDefault() ?? "");
            With(1.5, mate != "", "Still quarrels with {0} about which of them saw the other one first", mate);
            With(1, mate != "", "Has danced with {0} in the kitchen, slowly, because of the hip and because of the music", mate);
            With(1, dog != null, "Goes for a walk with {0} every day. It is not clear who leads whom", dog?.Name ?? "");
            With(1, cat != null, "Cannot get up, because {0} is asleep on the lap. This has been going on for days", cat?.Name ?? "");
            With(1, home is { Heritage: true }, "Lives in one of the oldest houses of {0}. They creak at the same time in the morning", town);
        }
        else
        {
            switch (p.Job)
            {
                case "farmer":
                    Add(1, spring, "Sowed the field and was watched from the fence by the birds. They took notes");
                    Add(1, spring, "Has planted beans along a string. The string has grown too");
                    Add(1, spring && t.Arrived > 20, "Has sown something that a guest brought up from down there. It came out, looked around and went back in");
                    Add(1, true, "Has a row of carrots that all point towards the stairs");
                    Add(1, true, "Pulled at a root for half a day. In the end it let go, or changed its mind");
                    Add(1, summer, "Put the scarecrow into the other corner. In the morning it stood in its old place");
                    Add(1, summer || spring, "Has sung to the beans. They have come closer");
                    Add(1, autumn, "Weighed the largest pumpkin on the scales of the smithy. It came to one knight in armour");
                    Add(1, autumn, "Counted the sacks, and then the mice, and wrote down the difference");
                    Add(1, winter, "Walked out to the field through the snow, only to see whether it is still there");
                    Add(1, true, "Was at the market with onions, and came home with other onions");
                    Add(1, spring || summer, "Found a bone in the field, put it back and dug a little to the left from then on");
                    Add(1, summer, "Has slept in the field to find out who eats the lettuce. It was somebody small, who left two coins");
                    Add(1.5, autumn && t.Wealth > 0.8, "It was a good harvest. The cart had to go twice, and the second time it sang");
                    Add(1.5, autumn && t.Wealth <= 0.8, "It was a thin harvest. The scarecrow has a better coat than the family");
                    With(1.5, autumn && Official("guildmaster") != null, "Has grown a turnip that looks like {0}, the guildmaster. It will not be sold", Official("guildmaster") is { } g ? First(g) : "");
                    Add(1, winter, "Repaired the tools all winter. One of them has now been repaired so often that it is a different one");
                    Add(1, true, "The field near the dungeon grows better than the others. Does not ask, and washes the carrots twice");
                    Add(1, t.Fields.Count >= 5, "Has moved the border stone back. The neighbour had moved it first. They have been doing this for years");
                    break;
                case "carpenter":
                    With(2, t.Buildings.Exists(b => b.State == BuildingState.Site), "Is working on a new house. One beam is crooked, and only {0} people will ever know", Number(1 + t.Folk.Count(o => o.Person!.Job == "carpenter")));
                    Add(1, true, "Has made a door for somebody who wanted to know how it looks from the other side when something knocks");
                    Add(1, true, "Dropped a hammer from a roof. It has been the talk of the street, and of one chicken");
                    Add(1, t.Wall > 0, "Put a board into the palisade with a name carved on the inside. Somebody will find it one day, or something");
                    Add(1, t.Mourned.Count > 0 || t.Graves.Count > 10, "Made a coffin and a cradle in the same week. The wood was from the same tree");
                    Add(1, winter, "Carved a horse out of a broken axe handle. It has three legs and looks proud of it");
                    break;
                case "guard":
                    With(2, t.Parties.Find(q => q.Lost > 0) != null, "A party went down with {0}, and {1} still on their feet. Has wiped out the number and written the new one", t.Parties.Find(q => q.Lost > 0) is { } lost ? Number(lost.Members.Count + lost.Lost) : "", t.Parties.Find(q => q.Lost > 0) is { } l2 ? Number(l2.Members.Count) : "");
                    Add(1, true, "Something knocked from below tonight, three times. It has not been written into the book");
                    Add(1, true, "Told a child to stay away from the stairs, and then the mother of the child, and then the priest");
                    Add(1, true, "Found a mushroom on the top step in the morning. Has put it back, and in the evening it was gone");
                    Add(1, t.Arrived > 30, "Can tell from the boots who will come back up. Has never told anybody, and has been wrong once");
                    Add(1, winter, "Stood at the gate all winter. The air that comes up from the stairs is warm, and nobody likes to say so");
                    Add(1, summer, "Slept at the post for a moment. When the eyes opened again, a rat was standing guard");
                    break;
                case "night_guard":
                    Add(1, true, "Heard steps behind their own steps tonight. They stopped one step too late");
                    Add(1, true, "Found a light in the graveyard at three in the morning. It was the priest, who could not sleep either");
                    Add(1, true, "Has carried home a member of the guild, a table and another member of the guild, in this order");
                    Add(1, WaveStrength > 0, "The well has been humming at night. Hummed back, because there was nobody to see it");
                    Add(1, winter, "Walked through the snow and found footprints. They were from the round before");
                    With(1, t.Animals.Exists(a => a.Kind == "cat"), "Shares the night with a cat called {0}. They have divided the streets between them", t.Animals.Find(a => a.Kind == "cat")?.Name ?? "");
                    break;
                case "trader":
                {
                    var scarce = Content.Materials.Where(m => t.PriceFactor(m.Id) > 1.7).ToList();
                    var plenty = Content.Materials.Where(m => t.PriceFactor(m.Id) < 0.5 && t.Stock.GetValueOrDefault(m.Id) > 10).ToList();
                    With(2, scarce.Count > 0, "Sold the last {0} for a price that was almost a joke. Nobody laughed, so it was not one", scarce.Count > 0 ? dice.Pick(scarce).Name.ToLowerInvariant() : "");
                    With(2, plenty.Count > 0, "Sits on a heap of {0} that nobody wants. Has begun to give it away with other things", plenty.Count > 0 ? dice.Pick(plenty).Name.ToLowerInvariant() : "");
                    Add(1, true, "Was paid with a coin that walked away in the night");
                    Add(1, true, "Has bought back the same lucky charm for the third time. The owners did not need it any more");
                    Add(1, t.Prosperity > 1.2, "Sold everything before noon and stood behind an empty table, very straight");
                    Add(1, t.Prosperity < 0.7, "Stood on the market until evening and sold one onion. It was a good onion");
                    Add(1, t.RenownLevel >= 1, "Sells small wooden dungeons to visitors. They have a hinge");
                    break;
                }
                case "baker":
                    Add(1, true, "Has baked a loaf in the shape of a slime. Everybody wanted it, and nobody wanted to cut it");
                    Add(1, true, "Was up at four, as always, and saw somebody go home who had better reasons");
                    Add(1, true, "Bakes one loaf too many every day, and never says for whom");
                    Add(1, winter, "In winter the whole street warms its hands at the oven, and each of them buys one roll, for the sake of order");
                    With(1.5, t.Parties.Count > 0, "Has baked bread for the party of {0} that keeps for ten days. It keeps for ten days because one cannot bite into it", t.Parties.Count > 0 ? First(t.Parties[0].Leader) : "");
                    break;
                case "teacher":
                    With(1.5, t.Folk.Exists(o => !o.Adult), "Has {0} children in the school this year. On some days it is one too many, and it is not always the same one", Number(t.Folk.Count(o => !o.Adult && YearsOld(o) >= 5)));
                    Add(1, true, "Asked the class what two and two is. One of them asked: before or after the dungeon");
                    Add(1, true, "Has taken away eleven slings, a bone and something that was still moving");
                    Add(1, true, "Read the class a book about the sea. Now they all want to know on which floor it is");
                    break;
                case "innkeeper":
                    With(1.5, t.Dish != null, "Has cooked \"{0}\" so often that it comes up in dreams. In the dreams it is not dead", t.Dish?.Name ?? "");
                    Add(1, t.TripsHome > 8, "Keeps the things that guests have left behind: nine gloves, a horn and a key that is always warm");
                    Add(1, true, "Has thrown out two guests, who then made friends in the street and came back in");
                    Add(1, true, "Has watered the beer. It was an accident, and since then it tastes better");
                    Add(1, winter, "Let somebody sleep behind the stove who could not pay. In the morning the wood was chopped");
                    Add(1, t.Fallen > 10, "Pours a small glass on the first evening of every season and leaves it on the counter. In the morning it is empty");
                    break;
                case "smith":
                    With(1, t.Shop.Exists(i => i.Name != ""), "Has {0} hanging in the shop and dusts it more often than necessary", t.Shop.Find(i => i.Name != "")?.FullName ?? "");
                    Add(1, true, "Repaired a helmet and found a dent from the inside. Has not asked");
                    Add(1, true, "Made a pair of hinges for the love of it. They open without a sound. Has hung nothing on them");
                    Add(1, true, "Somebody wanted a sword that glows. Has explained what glows down there, and why it is seen first");
                    Add(1, summer, "Was asked in the hottest week why it is so hot in the smithy");
                    break;
                case "merchant":
                    Add(1, true, "Counted the stock and had one thing more than in the book. It sits in the corner and has been given a price");
                    Add(1, true, "Has bought a map of floor one from four different people. They show four different floors");
                    Add(1, t.Prosperity > 1.2, "Has had to buy a larger chest. Knocked on it first, out of habit");
                    Add(1, t.Prosperity < 0.7, "Has written the old prices on the back of the new ones. One never knows");
                    With(1, t.Stock.GetValueOrDefault("bone") > 20, "Has {0} bones in the cellar and tells the guests that they are candlesticks", $"{t.Stock.GetValueOrDefault("bone")}");
                    break;
                case "priest":
                    With(1.5, t.Graves.Count(g => DaysSince(g.Tick) < Def.DaysPerYear) is > 1, "Has said the prayer at {0} graves in one year. It has four words, and one gets hoarse all the same", Number(t.Graves.Count(g => DaysSince(g.Tick) < Def.DaysPerYear)));
                    Add(1, true, "Prayed for rain, and got a letter from the farmers asking who had ordered this much of it");
                    Add(1, true, "Was asked whether the One Who Looks ever blinks. Has thought about it for three days");
                    Add(1, true, "Found somebody asleep on the last bench, still in armour. Read more quietly");
                    Add(1, _lastMiracle > 0 && DaysSince(_lastMiracle) < 80, "Something was looked at, and everybody knows it. Has put out more chairs, and is a little afraid");
                    break;
                case "enchanter":
                    Add(1, true, "Has enchanted a spoon by mistake. It is very sharp now, and it is not allowed near the soup");
                    Add(1, true, "The door has let in somebody it did not know. They have had a long talk, the two of them");
                    Add(1, true, "Wrote a rune for luck and sold it. The buyer lost it on the way home, and somebody found it");
                    Add(1, WaveStrength > 0, "All the candles leaned towards the stairs tonight. Has written down the hour");
                    break;
                case "guildmaster":
                    With(1.5, t.Fallen > 5, "Has written the letter to the families {0} times by now. Still begins it anew every time", $"{t.Fallen}");
                    With(1, t.Quests.Count > 0, "Has hung up a new notice: \"{0}\". Hung it lower, because the young ones do not read the upper ones", t.Quests.Count > 0 ? t.Quests[^1].Text : "");
                    Add(1, t.Arrived > 20, "Asked a newcomer why they want to go down there. \"Because it is there.\" Has given them a second bandage");
                    Add(1, true, "Has found the old book of members. The first page is in good order. The second one is not");
                    break;
                default:
                    Add(1, true, "Has painted the front door green. The neighbours are considering their doors");
                    Add(1, true, "Found a frog in the bucket and carried it back to the well. The next day it was in the bucket again");
                    Add(1, true, "Sat on the square with closed eyes and knew everybody by their steps. One of them was new");
                    Add(1, true, "Swept the doorstep, and then a little further, and was at the well by noon");
                    Add(1, true, "Was asked for the way to the dungeon. Pointed at it. They were standing in front of it");
                    Add(1, water, "Found a boot in the river and put it on the fence. In the morning it was a pair");
                    Add(1, true, "Has tried to sell an old clock. It has come back, with greetings");
                    Add(1, t.Arrived > 20, "Has sewn a hood for a customer who did not want to say for how many ears");
                    Add(1, true, "Ran after a cart through the whole town, with something that had fallen off. It was a cabbage");
                    Add(1, t.Parties.Count > 0, "Watched a party go down in the morning, and knew one of the coats. It was their own");
                    Add(1, true, "Mixed up salt and sugar. The cake went to the guild, and they have asked for the recipe");
                    Add(1, true, "Has whitewashed the wall behind the house, where only the hedge can see it");
                    Add(1, true, "Kept a place in line at the well for somebody who had gone home long ago");
                    Add(1, true, "Went into the forest for mushrooms and came back with a hedgehog");
                    Add(1, true, "Has carried water for half the street this week, because of a bet");
                    Add(1, true, "Repaired the fence, and found out that it had been the fence of the neighbour");
                    Add(1, water, "Has washed a coat in the river for the guild. The river was red until noon, and the coat is blue again");
                    Add(1, t.Arrived > 20, "Rents out a bed to people who are going down. Asks for the money in advance, and is sorry about that every time");
                    Add(1, true, "Has collected lost buttons for years. Today somebody came and asked for one");
                    break;
            }
            // What can happen to anybody.
            Add(0.8, true, "Has dreamed of a very long staircase, and was tired in the morning");
            Add(0.8, true, "Found a coin from a year that has not come yet. Has put it aside for later");
            Add(0.8, true, "Has taken in a parcel for the neighbour. It purrs");
            Add(0.8, true, "Has bought a new hat. Was greeted twice as often, until people saw who it was");
            Add(0.8, true, "Burned the soup, and served it under another name");
            Add(0.8, true, "Said something clever at the well. Only the bucket was there");
            Add(0.8, true, "Has written home. The letter became so long that it was easier to wait for a visit");
            Add(0.8, autumn || winter, "Mended the roof in the rain, because before that it was not clear where the hole was");
            Add(0.8, t.Things.Exists(o => o.Kind == "fountain"), "Threw a coin into the fountain and wished for it back");
            Add(1, t.Papers.Count > 3, "Has read the paper from the first line to the last, and has recognised a ladder");
            Add(0.8, t.Papers.Count > 3, "Has answered a small notice. The violin is better than people say");
            With(1.2, kid != null && YearsOld(kid) < 11, "{0} asked whether the dungeon is asleep. Said yes, and lay awake", kid != null ? First(kid) : "");
            With(1, kid != null && YearsOld(kid) >= 6, "Told {0} where bread comes from. {0} told them where slimes come from. It was the longer story", kid != null ? First(kid) : "");
            With(1, mate != "", "Walked through the whole town with {0}, hand in hand, to buy a nail", mate);
            With(1, mate != "", "{0} snores and does not believe it. The neighbours have been asked to come in and listen", mate);
            With(1, friend != "", "Planted a tree with {0}, exactly between the two houses. Now they wait to see which way it leans", friend);
            With(1, friend != "", "Was ill for a week. {0} brought soup every day, and ate half of it", friend);
            With(1, mate != "", "Has had a bad day, and {0} noticed it at the door. There was cake", mate);
            With(1, mate != "", "Has found the first letter from {0} in an old coat. The spelling has improved since then, the rest was good already", mate);
            With(0.8, mate != "" && p.Spouse?.Person?.Job == "", "Woke up at night and listened for the stairs. {0} was lying right there, and snored", mate);
            With(1.5, kid != null, "Taught {0} to swim, to whistle or to be quiet. One of the three has worked", kid != null ? First(kid) : "");
            With(1.2, kid != null, "Has carried {0} home from the square, asleep, with a stick in one hand that could not be taken away", kid != null ? First(kid) : "");
            With(1, kid != null && YearsOld(kid) >= 9, "{0} beat them at running for the first time. Has blamed the shoes", kid != null ? First(kid) : "");
            With(1.2, friend != "", "Helped {0} chop wood. Two axes, one stack, and all the news of the week", friend);
            With(1, friend != "", "Lent {0} seven coins. Has got back eight, and has not mentioned it", friend);
            With(1, friend != "", "Got lost in the fog with {0}, between the well and the inn", friend);
            With(1, n.Guest != 0, "{0} brought a small stone up from down there as a present. It lies on the windowsill and is sometimes in another place", First(n.GuestName));
            With(1, dog != null, "{0} has buried something in the garden. Has decided not to dig there", dog?.Name ?? "");
            With(1, cat != null, "{0} brought in a mouse. It had a very small sack with it", cat?.Name ?? "");
            Add(1, chickens, "One of the chickens lays eggs that are blue. They taste of nothing special, and it is better not to talk about it");
            Add(1, home is { Heritage: true }, "Lives in one of the first houses of the town. The roof leaks, but with dignity");
            Add(1, home != null && t.Buildings.Exists(b => b.State == BuildingState.Empty && Dist(b.DoorX, b.DoorY, home.DoorX, home.DoorY) < 14), "The house next door stands empty. Sweeps the step there too, when nobody is looking");
            Add(1, winter, "Shovelled snow from their own door towards that of the neighbour, and met the neighbour in the middle");
            Add(1, spring, "Opened all the windows today. A year came out");
            Add(0.8, n.Storms > 0, "Has had a second bolt put on the door since that day. Uses only the first one, to save the second");
            Add(1, WaveStrength > 0 && WaveReach <= FirstDungeonFloor + 2, "Woke up because the well was humming. It was a song that mother used to know");
            With(1, t.Protected.Count > 0, "Has read at the board that the {0} down there must not be hunted now. Finds that they have it better than some people", t.Protected.Count > 0 ? t.Protected.Keys.Order(StringComparer.Ordinal).First().Plural() : "");
            With(1, p.Place == "inn" && t.Dish != null, "Has eaten \"{0}\" at the inn. Did not ask, and was not told", t.Dish?.Name ?? "");
        }
        if (found.Count == 0) return;
        // Not what the neighbour has just told.
        var fresh = found.Where(f => _saidLately.LastIndexOf(f.Mark) < _saidLately.Count - 210 || !_saidLately.Contains(f.Mark)).ToList();
        if (fresh.Count == 0) return;
        double roll = dice.NextDouble() * fresh.Sum(f => f.Weight);
        var chosen = fresh[^1];
        foreach (var f in fresh) if ((roll -= f.Weight) < 0) { chosen = f; break; }
        _saidLately.Add(chosen.Mark);
        if (_saidLately.Count > 260) _saidLately.RemoveAt(0);
        n.Told.Add(chosen.Mark);
        n.Small.Add(TickCount);
        n.LastEntry = TickCount;
        c.Log(TickCount, chosen.Text);
    }
}
