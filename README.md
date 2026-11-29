# Preamble
[![About Me](https://img.shields.io/badge/ABOUT%20ME-BLAYMS.GITHUB.IO-FFD700?style=for-the-badge&labelColor=FFFFFF&color=FFD700&logoColor=111111)](https://blayms.github.io/about-me/)
[![Cyrillic Plus on GameBanana](https://img.shields.io/badge/GameBanana-FFFFFF?style=for-the-badge&logo=gamebanana&logoColor=000000&labelColor=FFD700)](https://gamebanana.com/mods/524258)<br>
### YouTube Video
[![IMAGE ALT TEXT HERE](https://img.youtube.com/vi/lPAOVQvV-rU/0.jpg)](https://www.youtube.com/watch?v=lPAOVQvV-rU)
<br><br><br><br><br><br>
![CyrillicPlus Logo](https://file.garden/aYiCQC9IC3ffGDkk/CyrillicPlusLogo.png)

### 🔴 WORKS WITH BALDI'S BASICS CLASSIC REMASTERED AS WELL!

### 🟢 As of now,
**A lot of characters look inaccurate still to this day, but a fix might come one day. 1.3 was released in a rush, bugs are 100% expected!**

Since Classic 1.4, people have wanted to translate Baldi's Basics into Russian, but the new text rendering system (TextMeshPro) didn't allow them to do that, so the only way was to replace the atlas textures.

It was clear that only one person could solve this problem - Micah himself. However, I recently found a temporary solution until he officially adds all Cyrillic (and etc) characters. I managed to create a BepInEx plugin that adds those Cyrillic (and etc) characters.

It simply generates TextMeshPro fonts at runtime, which look 100% identical to the game's fonts.

Be aware that some Cyrillic (and etc) characters look weird in small fonts. Micah had the same problem; he had to tweak all of that by hand.

## API

Since 1.3, an API was introduced that allows modders to extend existing fonts, load custom fonts, apply tweak files and some other operations on fonts!

The documentation is currently in the XML file OR find some examples in a first attached video (in Russian).

## Debug Mode

In your terminal, launch **BALDI.exe** with the `--tbbcyrp-debug` flag:

```
"D:\SteamLibrary\steamapps\common\Baldi's Basics Plus\BALDI.exe" --tbbcyrp-debug

```

and then **press F8** in game to open a glyph debug window!

## Source Code

The GitHub repository is currently private because it hasn't been fully set up yet.

<details>
  <summary><h2><b>Languages supported</b></h2></summary>

Please keep in mind that not all of them might have perfect support. Info was grabbed by FontDrop

🟢 **Green** - officially confirmed for success | 🔴 **Red** - officially confirmed for failure

* 🟢 Armenian
* 🟢 Belarusian
* 🟢 Bosnian
* 🟢 Bulgarian
* 🟢 Chechen
* 🟢 Macedonian
* 🟢 Russian
* 🟢 Russian (Pre-reform)
* 🟢 Serbian
* 🟢 Ukrainian
* 🟢 Greek
* 🟢 Afrikaans
* 🟢 Albanian
* 🟢 Asu
* 🟢 Basque
* 🟢 Bemba
* 🟢 Bena
* 🟢 Breton
* 🟢 Catalan
* 🟢 Chiga
* 🟢 Colognian
* 🟢 Cornish
* 🟢 Croatian
* 🟢 Czech
* 🟢 Danish
* 🟢 Dutch
* 🟢 Embu
* 🟢 English
* 🟢 Esperanto
* 🟢 Estonian
* 🟢 Faroese
* 🟢 Filipino
* 🟢 Finnish
* 🟢 French
* 🟢 Friulian
* 🟢 Galician
* 🟢 Ganda
* 🟢 German
* 🟢 Gusii
* 🟢 Hungarian
* 🟢 Icelandic
* 🟢 Inari Sami
* 🟢 Indonesian
* 🟢 Irish
* 🟢 Italian
* 🟢 Jola-Fonyi
* 🟢 Kabuverdianu
* 🟢 Kalaallisut
* 🟢 Kalenjin
* 🟢 Kamba
* 🟢 Kikuyu
* 🟢 Kinyarwanda
* 🟢 Latvian
* 🟢 Lithuanian
* 🟢 Lower Sorbian
* 🟢 Luo
* 🟢 Luxembourgish
* 🟢 Luyia
* 🟢 Machame
* 🟢 Makhuwa-Meetto
* 🟢 Makonde
* 🟢 Malagasy
* 🟢 Maltese
* 🟢 Manx
* 🟢 Meru
* 🟢 Morisyen
* 🟢 Northern Sami
* 🟢 North Ndebele
* 🟢 Norwegian Bokmål
* 🟢 Norwegian Nynorsk
* 🟢 Nyankole
* 🟢 Old-Church Slavonic
* 🟢 Oromo
* 🟢 Polish
* 🟢 Portuguese
* 🟢 Proto-Slavic
* 🟢 Quechua
* 🟢 Romansh
* 🟢 Rombo
* 🟢 Rundi
* 🟢 Rwa
* 🟢 Samburu
* 🟢 Sango
* 🔴 Sangu (acute misaligning?)
* 🟢 Scottish Gaelic
* 🟢 Sena
* 🟢 Serbian
* 🟢 Shambala
* 🟢 Shona
* 🟢 Slovak
* 🟢 Slovenian
* 🟢 Soga
* 🟢 Somali
* 🟢 Spanish
* 🟢 Swahili
* 🟢 Swedish
* 🟢 Swiss German
* 🟢 Taita
* 🟢 Teso
* 🟢 Turkish
* 🟢 Upper Sorbian
* 🟢 Uzbek (Latin)
* 🟢 Volapük
* 🟢 Vunjo
* 🟢 Walser
* 🟢 Welsh
* 🟢 Western Frisian
* 🟢 Zulu
</details>
