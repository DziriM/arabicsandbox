# Racines · bac à sable des racines arabes

Une page HTML unique pour apprendre le vocabulaire de l'arabe coranique par le système **racine + schème**.
On coule une racine de trois lettres dans un moule (وَزْن) et le mot apparaît, avec son sens, sa fréquence dans le Coran et des versets d'exemple.

## Utilisation

Ouvre `index.html` dans ton navigateur (double-clic). Rien à installer, rien à lancer.

Cinq vues :

| Vue | Ce qu'on y fait |
|---|---|
| **La forge** | Glisser un moule sur le creuset (ou cliquer dessus). Le mot se forme, les lettres de la racine en couleur. Point doré sur un moule : le mot existe dans le Coran pour cette racine. Clic sur une tuile pour changer une lettre et tester n'importe quelle racine. |
| **L'étoile** | Toute la famille d'une racine. Taille = fréquence, couleur = nature du mot. |
| **Les moules** | L'atlas des 73 schèmes, avec ce qu'ils expriment et des exemples sur plusieurs racines. |
| **Décomposer** | Écrire un mot (même avec و، ال، ـة…) : il se sépare en racine + moule. Reconnaît toutes les formes du Coran. |
| **Devinette** | Racine + moule, deviner le sens. Répétition espacée, progression gardée dans le navigateur. |

Options en haut à droite : voyelles affichées ou masquées, translittération.

Les polices (Amiri pour l'arabe, EB Garamond) se chargent depuis jsDelivr. Hors ligne, la page utilise les polices arabes de Windows.

## Structure

```
index.html                  la page (données incluses)
data/raw/                   corpus source (ne pas modifier)
data/moules.json            les 73 moules : schème, type, forme, explication
data/sens-fr.json           les sens français des 40 racines détaillées
data/roots.json             données générées (copie de ce qui est injecté dans la page)
tools/RootsBuilder/         générateur en C# (.NET 10)
tools/python/build.py       le même générateur en Python, en secours
```

## Régénérer les données

Après une modification de `data/moules.json` ou `data/sens-fr.json` :

```powershell
cd tools\RootsBuilder
dotnet run
```

Le programme relit le corpus, reclasse chaque mot, choisit les versets d'exemple, écrit `data/roots.json` et le réinjecte dans `index.html` entre les marqueurs `/*DATA_START*/` et `/*DATA_END*/`.

En secours : `python tools/python/build.py` produit exactement le même résultat.

## Ajouter une racine détaillée

1. Dans `data/sens-fr.json`, ajouter un bloc `{"racine": "...", "sens": "...", "lemmes": [...]}`.
2. Lancer `dotnet run` : il affiche « Sans sens » pour chaque lemme du corpus qui n'a pas encore de traduction. Il suffit de les ajouter au bloc.
3. `"forme"` sert quand le lemme du corpus est conjugué (par exemple `يَتَعَلَّمُ` affiché comme `تَعَلَّمَ`), `"masquer": true` ignore un lemme.

## Comment le classement fonctionne

Pour chaque mot, RootsBuilder cherche les trois lettres de la racine dans le lemme et les remplace par ف ع ل. Le résultat (par exemple مَسْجِد devient مَفْعِل) est comparé aux moules connus, en ignorant les détails d'écriture qui varient (soukoun, fatha devant alif, voyelle finale). Les étiquettes du corpus (forme verbale I à X, participe actif ou passif, nom d'action) priment pour les formes dérivées, ce qui règle les cas d'assimilation comme اصْطَبَرَ ou ادَّكَرَ.

Sur les 40 racines détaillées, 374 mots sur 381 entrent dans un moule. Les 7 autres (noms propres, emprunts, adjectifs de relation en ـِيّ) apparaissent dans la palette sous « Hors moules répertoriés ».

## Sources et limites

- **Corpus** : Quranic Arabic Corpus v0.4 (corpus.quran.com, Kais Dukes), dans la version corrigée de [mustafa0x/quran-morphology](https://github.com/mustafa0x/quran-morphology). Licence GNU GPL. Le texte des versets est reconstitué à partir de ce corpus (écriture uthmanie).
- **Sens français** : rédigés pour ce projet, à relire. Ce sont des repères pour apprendre, pas une traduction du Coran.
- **Mots non attestés** : la forge applique le moule mécaniquement. Pour les racines faibles (و، ي، ء) ou redoublées, la forme réelle diffère souvent ; la page le signale.
- **Translittération et prononciation** : approximatives. La prononciation utilise la voix arabe du navigateur, si Windows en a une.
