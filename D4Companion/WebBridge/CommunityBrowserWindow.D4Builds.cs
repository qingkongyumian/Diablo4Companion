using D4Companion.Entities;
using D4Companion.Helpers;
using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;

namespace D4Companion.WebBridge;

public partial class CommunityBrowserWindow
{
    private const string D4ReadyScript = """
        document.querySelector('.builder__header__description, #renameBuild') &&
        document.querySelector('.builder__gear__name')?.textContent.trim() ? true : null
        """;

    private async Task ReadD4BuildsAsync(DetectedCommunityBuild target, Stopwatch watch)
    {
        async Task<string> Run(string script)
        {
            if (_detected?.ImportTarget != target.ImportTarget || !IsVisible)
                throw new InvalidDataException("配装页已切换。");
            if (watch.Elapsed > TimeSpan.FromSeconds(80)) throw new TimeoutException();
            return await BrowserView.ExecuteScriptAsync(script);
        }

        var title = await Run("document.querySelector('#renameBuild')?.value || document.querySelector('.builder__header__description')?.textContent.trim()");
        var build = new D4BuildsBuild
        {
            Id = target.DisplayId,
            Name = JsonSerializer.Deserialize<string>(title) ?? target.DisplayId,
            Date = DateTime.Today.ToString("yyyy-MM-dd")
        };
        const string open = "if (!document.querySelector('.build-variant-dropdown.active')) document.querySelector('.item__arrow__icon--variant')?.click()";
        const string options = "document.querySelectorAll('.build-variant-dropdown .dropdown__option')";
        const string selected = "document.querySelector('.builder__variant__input')?.value";
        var original = JsonSerializer.Deserialize<string>(await Run(selected));
        await Run(open);
        await Task.Delay(150);
        var names = JsonSerializer.Deserialize<string[]>(await Run($"Array.from({options}, e => e.innerText.trim())")) ?? [];
        async Task Select(int i)
        {
            await Run(open);
            await Run($"{options}[{i}]?.click()");
            for (int retry = 0; retry < 15; retry++)
            {
                await Task.Delay(100);
                if (JsonSerializer.Deserialize<string>(await Run(selected))?.Trim() == names[i]) return;
            }
            throw new InvalidDataException($"无法切换到分支 {names[i]}，请重新加载页面。");
        }
        for (int i = 0; i < Math.Max(1, names.Length); i++)
        {
            if (names.Length > 0) await Select(i);
            await Run("document.querySelector('.builder__navigation__link')?.click()");
            await Task.Delay(150);
            var variant = JsonSerializer.Deserialize<D4BuildsBuildVariant>(await Run(D4EquipmentScript))
                ?? throw new InvalidDataException("未读到 D4Builds 装备。");
            variant.Name = names.Length > 0 ? names[i] : original ?? build.Name;
            if (_settingsManager.Settings.IsImportParagonD4BuildsEnabled)
            {
                await Run("document.querySelectorAll('.builder__navigation__link')[2]?.click()");
                for (int n = 0; n < 8; n++)
                {
                    await Task.Delay(125);
                    if (await Run("!!document.querySelector('.paragon__board__tile.active')") == "true") break;
                }
                variant.ParagonBoards = JsonSerializer.Deserialize<System.Collections.Generic.List<ParagonBoard>>(await Run(D4ParagonScript)) ?? [];
                await Run("document.querySelector('.builder__navigation__link')?.click()");
            }
            build.Variants.Add(variant);
        }
        int index = Array.IndexOf(names, original);
        if (index >= 0 && index != names.Length - 1) await Select(index);
        await Task.Run(() => _buildsManagerD4Builds.ImportPageBuild(build));
    }

    private const string D4EquipmentScript = """
        (() => {
          const text = selector => Array.from(document.querySelectorAll(selector), e => e.textContent.trim()).filter(Boolean);
          const names = text('.builder__gear__name');
          const slotKey = label => {
            const key = label.toLowerCase().replace(/[-\s]/g, '');
            return ({chestarmor:'chest', rangedweapon:'ranged', dualwieldweapon1:'weapon',
              dualwieldweapon2:'offhand', bludgeoningweapon:'weapon2', slashingweapon:'ranged'})[key] ?? key;
          };
          const ImportedEquipment = {};
          for (const el of document.querySelectorAll('.builder__gear__name')) {
            const key = slotKey(el.parentElement.innerText.trim().split('\n').at(-1));
            const OriginalName = el.textContent.trim();
            if (OriginalName) ImportedEquipment[key] = {OriginalName, Unique: !OriginalName.includes('Aspect')};
          }
          const stats = (...slots) => slots.flatMap(slot =>
            Array.from(document.querySelectorAll('.builder__stats__group.' + slot + ' .builder__stat'), row => {
              const IsImplicit = !!row.querySelector('.implicit') || row.classList.contains('implicit');
              const IsTempered = !!row.querySelector('img[alt="Tempering Stat"], .tempering');
              let label = row.querySelector('.filled')?.innerText ?? '';
              if (label === 'Primary Core Stat') {
                const classes = row.querySelector('.filled').classList;
                const stats = {sorcerer:'Intelligence',necromancer:'Intelligence',rogue:'Dexterity',spiritborn:'Dexterity',
                  barbarian:'Strength',paladin:'Strength',druid:'Willpower',warlock:'Willpower'};
                label = stats[Object.keys(stats).find(c => classes.contains(c))] ?? label;
              }
              if (IsImplicit) label = label.slice(label.indexOf(':')+1);
              if (IsTempered) label = label.split(' (')[0];
              return {SlotKey: slotKey(slot), IsImplicit, IsTempered, IsGreater: !!row.querySelector('.greater__affix__button--filled'),
                AffixText: label.replace(/^\+?\d+%?\s+/, '').trim()};
            }).filter(a => a.AffixText));
          return {
            AffixPreset: {ImportedEquipment},
            Aspect: names.filter(n => n.includes('Aspect')), Uniques: names.filter(n => !n.includes('Aspect')),
            Runes: text('.builder__gem__slot').filter(n => /^[a-z]{3,4}$/i.test(n)),
            Helm: stats('Helm'), Chest: stats('ChestArmor'), Gloves: stats('Gloves'), Pants: stats('Pants'),
            Boots: stats('Boots'), Amulet: stats('Amulet'), Ring: stats('Ring1','Ring2'),
            Weapon: stats('Weapon','BludgeoningWeapon','SlashingWeapon','Dual-WieldWeapon1','Dual-WieldWeapon2'),
            Ranged: stats('RangedWeapon'), Offhand: stats('Offhand')
          };
        })()
        """;

    private const string D4ParagonScript = """
        Array.from(document.querySelectorAll('.paragon__board'), board => {
          const rotation = (Number(board.style.transform.match(/rotate\((-?\d+)deg/)?.[1] || 0) % 360 + 360) % 360;
          const Nodes = Array(441).fill(false);
          for (const tile of board.querySelectorAll('.paragon__board__tile.active')) {
            let x = Number(tile.className.match(/\bc(\d+)/)?.[1])-1;
            let y = Number(tile.className.match(/\br(\d+)/)?.[1])-1;
            if (!(x>=0 && y>=0 && x<21 && y<21)) continue;
            for (let angle=0; angle<rotation; angle+=90) [x,y]=[20-y,x];
            Nodes[y*21+x] = true;
          }
          return {Nodes, Rotation: rotation+'°',
            Name: board.querySelector('.paragon__board__name')?.innerText.split('\n').find(s=>s.length>1) ?? '',
            Glyph: board.querySelector('.paragon__board__name__glyph')?.innerText.replace(/[()]/g,'') ?? ''};
        })
        """;
}
