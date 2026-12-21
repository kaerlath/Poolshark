namespace Poolshark.Core;

public sealed partial class BoardGame
{
    private sealed record TriviaEntry(int Category,string Text,string[] Answers,int Correct);
    private static readonly TriviaEntry[] OriginalTrialQuestions=
    [
        new(0,"Which planet has the highest average surface temperature?",["Mars","Venus","Mercury"],1),
        new(0,"What gas do plants primarily absorb during photosynthesis?",["Oxygen","Nitrogen","Carbon dioxide"],2),
        new(0,"Which part of a cell contains most of its genetic information?",["Nucleus","Membrane","Ribosome"],0),
        new(0,"What is the chemical symbol for gold?",["Ag","Au","Fe"],1),
        new(0,"Which is the largest planet in our solar system?",["Saturn","Neptune","Jupiter"],2),
        new(0,"What type of animal is a dolphin?",["Mammal","Fish","Reptile"],0),
        new(0,"What is the SI unit of electrical resistance?",["Volt","Ohm","Watt"],1),
        new(0,"Which organ pumps blood around the human body?",["Lungs","Liver","Heart"],2),
        new(0,"What is the hardest naturally occurring mineral on the Mohs scale?",["Diamond","Quartz","Topaz"],0),
        new(0,"Which force holds planets in orbit around the Sun?",["Friction","Gravity","Magnetism"],1),
        new(0,"What is the main gas in Earth's atmosphere?",["Oxygen","Argon","Nitrogen"],2),
        new(0,"How many bones are in the typical adult human skeleton?",["206","186","226"],0),
        new(1,"Which ocean lies between Africa and Australia?",["Atlantic","Pacific","Indian"],2),
        new(1,"Which country contains the city of Kyoto?",["Japan","China","South Korea"],0),
        new(1,"Which country has the city of Reykjavik as its capital?",["Norway","Iceland","Finland"],1),
        new(1,"Which river flows through Paris?",["Thames","Rhine","Seine"],2),
        new(1,"Where is the Atacama Desert mainly located?",["Chile","Egypt","Australia"],0),
        new(1,"Which continent is the Amazon rainforest in?",["Asia","South America","Africa"],1),
        new(1,"Which sea separates Italy from the Balkan Peninsula?",["Baltic","Black","Adriatic"],2),
        new(1,"Which country is home to the city of Porto?",["Portugal","Spain","Italy"],0),
        new(1,"What is the capital of New Zealand?",["Auckland","Wellington","Christchurch"],1),
        new(1,"Which mountain range separates much of Europe from Asia?",["Andes","Alps","Urals"],2),
        new(1,"Which country contains the city of Marrakech?",["Morocco","Tunisia","Jordan"],0),
        new(1,"Which river runs through Cairo?",["Tigris","Nile","Jordan"],1),
        new(2,"Who painted The Starry Night?",["Vincent van Gogh","Claude Monet","Georgia O'Keeffe"],0),
        new(2,"Which instrument has keys, hammers, and strings?",["Flute","Piano","Trumpet"],1),
        new(2,"Who composed The Four Seasons?",["Bach","Mozart","Vivaldi"],2),
        new(2,"Which artist sculpted the famous marble David in Florence?",["Michelangelo","Donatello","Rodin"],0),
        new(2,"Which color results from mixing blue and yellow paint?",["Purple","Green","Orange"],1),
        new(2,"Who wrote the ballet Swan Lake's music?",["Chopin","Debussy","Tchaikovsky"],2),
        new(2,"What technique uses tiny dots to form an image?",["Pointillism","Fresco","Collage"],0),
        new(2,"Which instrument typically has six strings?",["Violin","Guitar","Double bass"],1),
        new(2,"Which artist is associated with melting clocks?",["Picasso","Monet","Salvador Dali"],2),
        new(2,"What is the term for an unaccompanied vocal performance?",["A cappella","Overture","Crescendo"],0),
        new(2,"Which art form uses folded paper?",["Mosaic","Origami","Etching"],1),
        new(2,"Which instrument is played with a bow?",["Clarinet","Trombone","Cello"],2),
        new(3,"Which civilization built Machu Picchu?",["Maya","Inca","Roman"],1),
        new(3,"Who was the first person to walk on the Moon?",["Yuri Gagarin","Buzz Aldrin","Neil Armstrong"],2),
        new(3,"Which ancient civilization built the pyramids at Giza?",["Egyptian","Greek","Persian"],0),
        new(3,"In which year did the Berlin Wall fall?",["1979","1989","1999"],1),
        new(3,"Which city was buried by the eruption of Vesuvius in 79 CE?",["Sparta","Athens","Pompeii"],2),
        new(3,"Which civilization used cuneiform writing?",["Sumerian","Viking","Aztec"],0),
        new(3,"Who was the first female Nobel Prize winner?",["Ada Lovelace","Marie Curie","Florence Nightingale"],1),
        new(3,"Which empire was ruled by Augustus?",["Ottoman","Byzantine","Roman"],2),
        new(3,"Which explorer's expedition first circumnavigated the globe?",["Ferdinand Magellan","Marco Polo","James Cook"],0),
        new(3,"Which city hosted the first modern Olympic Games in 1896?",["Paris","Athens","London"],1),
        new(3,"The Rosetta Stone helped decipher which writing system?",["Cuneiform","Linear B","Egyptian hieroglyphs"],2),
        new(3,"Which ancient Greek city was famous for its military society?",["Sparta","Corinth","Thebes"],0),
        new(4,"What word means both a river's edge and a financial institution?",["Bank","Port","Mint"],0),
        new(4,"What is a word with the opposite meaning of another word?",["Synonym","Antonym","Homophone"],1),
        new(4,"What is a word or phrase that reads the same backward and forward?",["Anagram","Homonym","Palindrome"],2),
        new(4,"What is a five-line humorous poem called?",["Limerick","Haiku","Sonnet"],0),
        new(4,"What punctuation ends a direct question?",["Colon","Question mark","Comma"],1),
        new(4,"Which term describes words that sound like the noises they represent?",["Metaphor","Simile","Onomatopoeia"],2),
        new(4,"What is a word formed by rearranging another word's letters?",["Anagram","Acronym","Antonym"],0),
        new(4,"Which language is the source of the word 'karaoke'?",["Korean","Japanese","Italian"],1),
        new(4,"Which word is an example of an adjective?",["Quickly","Run","Blue"],2),
        new(4,"Which prefix means 'before'?",["Pre-","Post-","Anti-"],0),
        new(4,"What is the plural of 'criterion'?",["Criterions","Criteria","Criteriones"],1),
        new(4,"Which letter comes immediately after Q in the English alphabet?",["S","P","R"],2),
        new(5,"Which chess piece moves in an L shape?",["Bishop","Rook","Knight"],2),
        new(5,"How many players are on a soccer team on the field at full strength?",["11","9","13"],0),
        new(5,"How many pins start a standard ten-pin bowling frame?",["Eight","Ten","Twelve"],1),
        new(5,"What is the highest standard single-dart score?",["50","57","60"],2),
        new(5,"What is a tennis score of zero called?",["Love","Nil","Duck"],0),
        new(5,"How many sides does a standard d20 have?",["12","20","24"],1),
        new(5,"In chess, what is a draw when a player cannot move but is not in check?",["Checkmate","Castling","Stalemate"],2),
        new(5,"Which sport uses a shuttlecock?",["Badminton","Squash","Tennis"],0),
        new(5,"How many cards are in a standard deck without jokers?",["48","52","54"],1),
        new(5,"Which pool ball is traditionally black?",["9","1","8"],2),
        new(5,"How many points is a basketball free throw worth?",["One","Two","Three"],0),
        new(5,"How many bases are on a baseball diamond, including home plate?",["Three","Four","Five"],1)
    ];

    private static readonly TriviaEntry[] TrialQuestions=LoadTrialQuestions();

    private static TriviaEntry[] LoadTrialQuestions()
    {
        var questions=new List<TriviaEntry>(OriginalTrialQuestions);
        var seen=new HashSet<string>(OriginalTrialQuestions.Select(q=>q.Text),StringComparer.OrdinalIgnoreCase);
        using var resource=typeof(BoardGame).Assembly.GetManifestResourceStream("Poolshark.TrialDeck.OpenTrivia")
            ??throw new InvalidOperationException("The Bright Trial question library is missing.");
        using var reader=new StreamReader(resource);
        while(reader.ReadLine() is { } line)
        {
            var fields=line.Split('\t');
            if(fields.Length!=6||!int.TryParse(fields[0],out int category)||category is <0 or >5||
               fields.Skip(1).Any(string.IsNullOrWhiteSpace)||fields.Skip(2).Distinct(StringComparer.OrdinalIgnoreCase).Count()!=4)
                throw new InvalidDataException("Invalid Bright Trial question entry.");
            if(seen.Add(fields[1]))questions.Add(new(category,fields[1],fields[2..],0));
        }
        return questions.ToArray();
    }

    public static int[] TrialQuestionCounts=>Enumerable.Range(0,6)
        .Select(category=>TrialQuestions.Count(q=>q.Category==category)).ToArray();

    // One history belongs to a room (or local practice session). Each
    // category refills independently, and the final question uses a category
    // that still has unseen questions.
    public sealed class TrialQuestionDeck
    {
        private static readonly int[][] ByCategory=Enumerable.Range(0,6)
            .Select(category=>Enumerable.Range(0,TrialQuestions.Length)
                .Where(i=>TrialQuestions[i].Category==category).ToArray()).ToArray();
        private readonly HashSet<int> used=[];

        internal int Draw(int category)
        {
            if(category<0)
            {
                var available=Enumerable.Range(0,6).Where(c=>ByCategory[c].Any(i=>!used.Contains(i))).ToArray();
                if(available.Length==0){used.Clear();available=Enumerable.Range(0,6).ToArray();}
                category=available[System.Security.Cryptography.RandomNumberGenerator.GetInt32(available.Length)];
            }
            var candidates=ByCategory[category].Where(i=>!used.Contains(i)).ToArray();
            if(candidates.Length==0)
            {
                used.ExceptWith(ByCategory[category]);
                candidates=ByCategory[category];
            }
            int question=candidates[System.Security.Cryptography.RandomNumberGenerator.GetInt32(candidates.Length)];
            used.Add(question);
            return question;
        }
    }
}
