// RootsBuilder : lit le corpus morphologique du Coran, classe chaque mot (racine + moule),
// choisit des versets d'exemple, puis écrit data/roots.json et l'injecte dans index.html.
//
// Usage :  cd tools/RootsBuilder  puis  dotnet run
//          (ou dotnet run -- <dossier du projet> si on le lance d'ailleurs)

using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using RootsBuilder;

Console.OutputEncoding = Encoding.UTF8;

var projet = Chemins.TrouverProjet(args.Length > 0 ? args[0] : Directory.GetCurrentDirectory());
Console.WriteLine($"Projet : {projet}");

var moulesJson = JsonNode.Parse(File.ReadAllText(Path.Combine(projet, "data", "moules.json")))!.AsArray();
var moules = moulesJson.Select(m => new Moule(
    (string)m!["id"]!, (string)m["wazn"]!, (string)m["type"]!, (int)m["forme"]!,
    m["alt"]!.AsArray().Select(x => (string)x!).ToList(), (string)m["pos"]!)).ToList();

var sensDoc = JsonNode.Parse(File.ReadAllText(Path.Combine(projet, "data", "sens-fr.json")))!;
var ordre = new List<string>();
var sensRacine = new Dictionary<string, string>();
var sensLemme = new Dictionary<(string, string), (string Sens, string? Forme)>();
foreach (var bloc in sensDoc["racines"]!.AsArray())
{
    var r = (string)bloc!["racine"]!;
    ordre.Add(r);
    sensRacine[r] = (string)bloc["sens"]!;
    foreach (var e in bloc["lemmes"]!.AsArray())
    {
        var lemme = Arabe.Nfc((string)e!["lemme"]!);
        var masquer = e["masquer"] is JsonNode mq && (bool)mq;
        var forme = e["forme"] is JsonNode f ? Arabe.Nfc((string)f!) : null;
        sensLemme[(r, lemme)] = (masquer ? "-" : (string)e["sens"]!, forme);
    }
}

var classeur = new Classeur(moules);

// ---------- lecture du corpus ----------
var lemmes = new Dictionary<(string Racine, string Lemme), Entree>();
var ordreLemmes = new List<Entree>();
var versets = new Dictionary<string, List<string>>();
var formes = new Dictionary<string, List<(string, string)>>();
var tagsUtiles = new HashSet<string> { "ACT_PCPL", "PASS_PCPL", "VN", "PN", "ADJ" };

foreach (var ligne in File.ReadLines(Path.Combine(projet, "data", "raw", "quran-morphology.txt"), Encoding.UTF8))
{
    var p = ligne.TrimEnd('\r', '\n').Split('\t');
    if (p.Length < 4) continue;
    var (loc, forme, pos, feat) = (p[0], p[1], p[2], p[3]);
    var l = loc.Split(':');
    var reference = $"{l[0]}:{l[1]}";
    var wi = int.Parse(l[2]) - 1;
    if (!versets.TryGetValue(reference, out var mots)) versets[reference] = mots = new List<string>();
    while (mots.Count <= wi) mots.Add("");
    mots[wi] += Arabe.Nfc(forme);

    var f = feat.Split('|');
    var racine = f.FirstOrDefault(x => x.StartsWith("ROOT:"))?[5..];
    var lem = f.FirstOrDefault(x => x.StartsWith("LEM:")) is string s ? Arabe.Nfc(s[4..]) : null;
    if (racine is null || lem is null) continue;
    var vf = f.FirstOrDefault(x => x.StartsWith("VF:"))?[3..] ?? "";
    var tags = f.Where(tagsUtiles.Contains);

    var cle = Arabe.Normal(Arabe.Nfc(forme));
    if (!formes.TryGetValue(cle, out var fl)) formes[cle] = fl = new List<(string, string)>();
    if (!fl.Contains((racine, lem))) fl.Add((racine, lem));

    if (!lemmes.TryGetValue((racine, lem), out var e))
    {
        e = new Entree(racine, lem, pos, vf);
        lemmes[(racine, lem)] = e;
        ordreLemmes.Add(e);
    }
    foreach (var t in tags) e.Tags.Add(t);
    if (e.Vf == "" && vf != "") e.Vf = vf;
    if (e.Occ.Count == 0 || e.Occ[^1] != (reference, wi)) e.Occ.Add((reference, wi));
}

// ---------- racines détaillées ----------
var versetsUtiles = new HashSet<string>();
var racines = new JsonArray();
int classes = 0, nonClasses = 0;
var nonRepertories = new List<string>();
foreach (var r in ordre)
{
    var liste = new JsonArray();
    int total = 0;
    foreach (var e in ordreLemmes.Where(x => x.Racine == r).OrderByDescending(x => x.Occ.Count))
    {
        if (!sensLemme.TryGetValue((r, e.Lemme), out var s))
        {
            Console.WriteLine($"Sans sens : {r} {e.Lemme}");
            s = ("", null);
        }
        if (s.Sens == "-") continue;
        var canon = s.Forme ?? e.Lemme;
        var c = classeur.Classer(canon, r, e.Pos, e.Vf, e.Tags);
        if (c.Moule is null) { nonClasses++; nonRepertories.Add($"{r} {canon} {c.Wazn}"); } else classes++;

        // exemples : un par verset (dernière occurrence), les versets les plus courts d'abord
        var parVerset = new Dictionary<string, (string Ref, int Wi)>();
        var ordreV = new List<string>();
        foreach (var o in e.Occ) { if (!parVerset.ContainsKey(o.Ref)) ordreV.Add(o.Ref); parVerset[o.Ref] = o; }
        var exemples = ordreV.Select(v => parVerset[v])
            .OrderBy(o => versets[o.Ref].Count).ThenBy(o => Num(o.Ref).Sourate).ThenBy(o => Num(o.Ref).Verset)
            .Take(3).ToList();
        foreach (var x in exemples) versetsUtiles.Add(x.Ref);

        total += e.Occ.Count;
        liste.Add(new JsonObject
        {
            ["l"] = canon,
            ["c"] = canon != e.Lemme ? e.Lemme : null,
            ["s"] = s.Sens,
            ["p"] = e.Pos,
            ["f"] = e.Vf == "" ? 0 : int.Parse(e.Vf),
            ["t"] = new JsonArray(e.Tags.OrderBy(t => t, StringComparer.Ordinal).Select(t => (JsonNode)t!).ToArray()),
            ["n"] = e.Occ.Count,
            ["w"] = c.Wazn,
            ["ri"] = c.Ri is null ? null : new JsonArray(c.Ri.Select(i => (JsonNode)i).ToArray()),
            ["m"] = c.Moule,
            ["fem"] = c.Feminin,
            ["ex"] = new JsonArray(exemples.Select(x => (JsonNode)new JsonArray(x.Ref, x.Wi)).ToArray()),
        });
    }
    racines.Add(new JsonObject { ["r"] = r, ["sens"] = sensRacine[r], ["n"] = total, ["lem"] = liste });
}

// ---------- toutes les autres racines (sans sens ni exemples) ----------
var autres = new JsonObject();
foreach (var e in ordreLemmes)
{
    if (sensRacine.ContainsKey(e.Racine)) continue;
    var c = classeur.Classer(e.Lemme, e.Racine, e.Pos, e.Vf, e.Tags);
    if (autres[e.Racine] is not JsonArray arr) autres[e.Racine] = arr = new JsonArray();
    arr.Add(new JsonArray(e.Lemme, e.Pos, e.Vf == "" ? 0 : int.Parse(e.Vf), e.Occ.Count, c.Wazn ?? "", c.Moule ?? "",
        new JsonArray((c.Ri ?? new List<int>()).Select(i => (JsonNode)i).ToArray())));
}

var versetsJson = new JsonObject();
foreach (var v in versetsUtiles.OrderBy(v => Num(v).Sourate).ThenBy(v => Num(v).Verset))
    versetsJson[v] = string.Join(' ', versets[v]);

var formesJson = new JsonObject();
foreach (var (k, v) in formes) formesJson[k] = string.Join(';', v.Select(x => x.Item1 + "|" + x.Item2));

var donnees = new JsonObject
{
    ["moules"] = moulesJson.DeepClone(),
    ["racines"] = racines,
    ["autres"] = autres,
    ["versets"] = versetsJson,
    ["formes"] = formesJson,
    ["source"] = "Quranic Arabic Corpus v0.4 (corpus.quran.com), version corrigée mustafa0x/quran-morphology, licence GNU GPL",
};

var options = new JsonSerializerOptions { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping, WriteIndented = false };
var texte = donnees.ToJsonString(options);
var utf8 = new UTF8Encoding(false);
File.WriteAllText(Path.Combine(projet, "data", "roots.json"), texte, utf8);

// ---------- injection dans index.html ----------
var page = Path.Combine(projet, "index.html");
var html = File.ReadAllText(page, Encoding.UTF8);
const string debut = "/*DATA_START*/", fin = "/*DATA_END*/";
int iDebut = html.IndexOf(debut, StringComparison.Ordinal), iFin = html.IndexOf(fin, StringComparison.Ordinal);
if (iDebut < 0 || iFin < 0) throw new InvalidOperationException("Marqueurs DATA_START / DATA_END introuvables dans index.html");
iDebut += debut.Length;
html = html[..iDebut] + texte.Replace("</", "<\\/") + html[iFin..];
File.WriteAllText(page, html, utf8);

Console.WriteLine($"Racines détaillées : {ordre.Count} · mots classés : {classes} · hors moules : {nonClasses}");
foreach (var x in nonRepertories) Console.WriteLine($"  schème non répertorié : {x}");
Console.WriteLine($"Autres racines : {autres.Count} · versets d'exemple : {versetsUtiles.Count} · formes indexées : {formes.Count}");
Console.WriteLine($"Écrit : data/roots.json ({new FileInfo(Path.Combine(projet, "data", "roots.json")).Length / 1024} Ko) et index.html");

static (int Sourate, int Verset) Num(string reference)
{
    var p = reference.Split(':');
    return (int.Parse(p[0]), int.Parse(p[1]));
}

namespace RootsBuilder
{
    record Moule(string Id, string Wazn, string Type, int Forme, List<string> Alt, string Pos);

    class Entree(string racine, string lemme, string pos, string vf)
    {
        public string Racine { get; } = racine;
        public string Lemme { get; } = lemme;
        public string Pos { get; } = pos;
        public string Vf { get; set; } = vf;
        public HashSet<string> Tags { get; } = new();
        public List<(string Ref, int Wi)> Occ { get; } = new();
    }

    record Classement(string? Wazn, string? Moule, bool Feminin, List<int>? Ri);

    static class Chemins
    {
        public static string TrouverProjet(string depart)
        {
            var d = new DirectoryInfo(Path.GetFullPath(depart));
            while (d is not null)
            {
                if (File.Exists(Path.Combine(d.FullName, "data", "raw", "quran-morphology.txt")) &&
                    File.Exists(Path.Combine(d.FullName, "index.html")))
                    return d.FullName;
                d = d.Parent;
            }
            throw new DirectoryNotFoundException("Dossier du projet introuvable (il doit contenir index.html et data/raw/quran-morphology.txt).");
        }
    }

    static class Arabe
    {
        public const string Fatha = "َ", Damma = "ُ", Kasra = "ِ", Soukoun = "ْ", Chadda = "ّ";
        public const string Courtes = Fatha + Damma + Kasra;
        public const string Hamzas = "ءأإؤئ";
        static readonly HashSet<char> Signes = new("ًٌٍَُِّْٰٕٓٔۡۢۥۦۭٖ۪ۣ۟۠۫۬ۨۖۗۘۙۚۛۜ");
        static readonly Regex Harakat = new("[ً-ْٰٓ-ٕۡ۟۠ۢ-ۭٖ]");

        public static string Nfc(string s) => s.Normalize(NormalizationForm.FormC);

        public static bool EstSigne(char c) => Signes.Contains(c);

        /// Clé de comparaison des schèmes : on ignore les détails d'écriture qui varient d'une source à l'autre.
        public static string Cle(string w)
        {
            w = Nfc(w).Replace("ـ", "").Replace(Soukoun, "").Replace("ۡ", "");
            foreach (var t in new[] { "ً", "ٌ", "ٍ" }) w = w.Replace(t, "");
            w = w.Replace("ٰ", "ا").Replace("ٱ", "ا");
            w = Regex.Replace(w, "([" + Courtes + "])" + Chadda, Chadda + "$1");   // chadda avant la voyelle
            w = Regex.Replace(w, Fatha + "(?=" + Chadda + "?ا)", "");             // fatha devant alif
            w = Regex.Replace(w, "^ا[" + Courtes + "]", "ا");                      // voyelle sur l'alif initial
            w = Regex.Replace(w, "[" + Courtes + "]$", "");                         // voyelle finale
            return w;
        }

        /// Forme de recherche : sans aucune voyelle, alifs et ta marbouta unifiés.
        public static string Normal(string x)
        {
            x = Harakat.Replace(x.Replace("ٰ", "ا"), "");
            foreach (var (a, b) in new[] { ("ٱ", "ا"), ("أ", "ا"), ("إ", "ا"), ("آ", "ا"), ("ى", "ي"), ("ة", "ه"), ("ـ", "") })
                x = x.Replace(a, b);
            return x;
        }
    }

    class Classeur
    {
        readonly List<Moule> moules;
        readonly Dictionary<string, Moule> parId;
        readonly Dictionary<(string Cle, string Pos), string> parCle = new();

        public Classeur(List<Moule> moules)
        {
            this.moules = moules;
            parId = moules.ToDictionary(m => m.Id);
            foreach (var m in moules)
                foreach (var wz in new[] { m.Wazn }.Concat(m.Alt))
                    parCle.TryAdd((Arabe.Cle(wz), m.Pos), m.Id);
        }

        static bool LettreRacine(char c, char r) =>
            r is 'أ' or 'ء' ? Arabe.Hamzas.Contains(c) || c == 'ا' : c == r;

        /// Toutes les façons de reconnaître les 3 lettres de la racine dans le mot, les plus à gauche du mot en dernier.
        List<(string Wazn, List<int> Ri)> Candidats(string lemme, string racine)
        {
            var res = new List<(int Somme, string Wazn, List<int> Ri)>();
            if (racine.Length != 3) return new();
            var lettres = lemme.Select((c, i) => (I: i, C: c)).Where(x => !Arabe.EstSigne(x.C)).ToList();
            for (int a = 0; a < lettres.Count; a++)
                for (int b = a + 1; b < lettres.Count; b++)
                    for (int c = b + 1; c < lettres.Count; c++)
                    {
                        int[] combo = { a, b, c };
                        if (!Enumerable.Range(0, 3).All(k => LettreRacine(lettres[combo[k]].C, racine[k]))) continue;
                        var w = lemme.ToCharArray();
                        w[lettres[a].I] = 'ف'; w[lettres[b].I] = 'ع'; w[lettres[c].I] = 'ل';
                        res.Add((a + b + c, new string(w), new List<int> { lettres[a].I, lettres[b].I, lettres[c].I }));
                    }
            return res.OrderByDescending(x => x.Somme).Select(x => (x.Wazn, x.Ri)).ToList();
        }

        (string? Id, bool Feminin) TrouverMoule(string wazn, string pos)
        {
            var k = Arabe.Cle(wazn);
            if (parCle.TryGetValue((k, pos), out var id)) return (id, false);
            if (k.EndsWith("ة"))
            {
                var k2 = Regex.Replace(k, "[" + Arabe.Courtes + "]?ة$", "");
                if (parCle.TryGetValue((k2, pos), out id)) return (id, true);
            }
            return (null, false);
        }

        public Classement Classer(string lemme, string racine, string pos, string vf, ICollection<string> tags)
        {
            var cands = Candidats(lemme, racine);
            string? wazn = null, mid = null; bool fem = false; List<int>? ri = null;
            foreach (var (c, pr) in cands)
            {
                var (mm, f) = TrouverMoule(c, pos);
                if (mm is not null) { wazn = c; mid = mm; fem = f; ri = pr; break; }
            }
            if (wazn is null && cands.Count > 0) (wazn, ri) = cands[0];

            // les étiquettes du corpus (forme verbale, participe, nom d'action) priment pour les formes dérivées
            int n = vf == "" ? 0 : int.Parse(vf);
            string? tagMid = null;
            if (pos == "V" && n > 0) tagMid = "v" + n;
            else if (tags.Contains("ACT_PCPL") && n > 0) tagMid = "pa" + n;
            else if (tags.Contains("PASS_PCPL") && n > 0) tagMid = "pp" + n;
            else if (tags.Contains("VN") && n >= 2)
            {
                var opts = moules.Where(m => m.Type == "nom d'action" && m.Forme == n).Select(m => m.Id).ToList();
                tagMid = mid is not null && opts.Contains(mid) ? mid : opts.FirstOrDefault();
            }
            if (tagMid is not null && parId.ContainsKey(tagMid) && tagMid != mid)
            {
                var garder = mid is not null && parId[mid].Forme == n && parId[mid].Type == parId[tagMid].Type;
                if (!garder)
                {
                    mid = tagMid;
                    fem = fem || (lemme.EndsWith("ة") && !parId[tagMid].Wazn.EndsWith("ة"));
                }
            }
            return new Classement(wazn, mid, fem, ri);
        }
    }
}
