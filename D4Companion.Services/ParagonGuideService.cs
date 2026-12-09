using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Encodings.Web;
using System.Text.Json;

namespace D4Companion.Services
{
    public sealed record ParagonBoardStep(
        int BoardOrder,
        string BoardId,
        string BoardNameZh,
        string BoardNameEn,
        string GlyphNameZh,
        string GlyphNameEn,
        string LegendaryNodeZh,
        string RouteTipZh,
        int TargetGlyphRank);

    public sealed class ParagonProgressState
    {
        public string SelectedClassId { get; set; } = "sorc";
        public HashSet<string> CompletedBoardIds { get; set; } = new(StringComparer.OrdinalIgnoreCase);
        public HashSet<string> Glyph46BoardIds { get; set; } = new(StringComparer.OrdinalIgnoreCase);
        public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
    }

    /// <summary>
    /// Phase 4.11 #5: Topmost Translucent Paragon Board Follow-Along Assistant.
    /// Provides curated 5-board Paragon routes & glyph socketing order for all 8 classes with persistent progress.
    /// Zero memory reading; persists progress atomically in Config/ParagonProgress.json.
    /// </summary>
    public sealed class ParagonGuideService
    {
        private static readonly JsonSerializerOptions JsonOptions = new()
        {
            WriteIndented = true,
            PropertyNameCaseInsensitive = true,
            Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
        };

        private readonly object _sync = new();
        private readonly string _progressPath;
        private ParagonProgressState _state = new();

        public event EventHandler? StateChanged;

        public ParagonGuideService(string? progressPath = null)
        {
            _progressPath = string.IsNullOrWhiteSpace(progressPath)
                ? Path.Combine("Config", "ParagonProgress.json")
                : progressPath;
            Load();
        }

        public ParagonProgressState GetStateCopy()
        {
            string json;
            lock (_sync) json = JsonSerializer.Serialize(_state, JsonOptions);
            var copy = JsonSerializer.Deserialize<ParagonProgressState>(json, JsonOptions) ?? new ParagonProgressState();
            copy.CompletedBoardIds = new HashSet<string>(copy.CompletedBoardIds, StringComparer.OrdinalIgnoreCase);
            copy.Glyph46BoardIds = new HashSet<string>(copy.Glyph46BoardIds, StringComparer.OrdinalIgnoreCase);
            return copy;
        }

        public void SetClass(string classId)
        {
            lock (_sync) _state.SelectedClassId = string.IsNullOrWhiteSpace(classId) ? "sorc" : classId;
            SaveAndNotify();
        }

        public void SetBoardCompleted(string boardId, bool done)
        {
            lock (_sync)
            {
                if (done) _state.CompletedBoardIds.Add(boardId);
                else _state.CompletedBoardIds.Remove(boardId);
            }
            SaveAndNotify();
        }

        public void SetGlyph46(string boardId, bool done)
        {
            lock (_sync)
            {
                if (done) _state.Glyph46BoardIds.Add(boardId);
                else _state.Glyph46BoardIds.Remove(boardId);
            }
            SaveAndNotify();
        }

        public IReadOnlyList<(string ClassId, string LabelZh, string LabelEn)> GetAllClasses() =>
        [
            ("sorc", "巫师（闪电矛 / 九头蛇）", "Sorcerer"),
            ("barb", "野蛮人（威猛投掷 / 地震）", "Barbarian"),
            ("druid", "德鲁伊（大灾变 / 闪电风暴）", "Druid"),
            ("necro", "死灵法师（血潮压制 / 召唤）", "Necromancer"),
            ("rogue", "游侠（刀锋之舞 / 死亡陷阱）", "Rogue"),
            ("spiritborn", "灵巫（飞羽齐射 / 压制）", "Spiritborn"),
            ("paladin", "圣骑士（祝福之锤 / 圣盾）", "Paladin"),
            ("warlock", "术士（狱火诅咒 / 恶魔契约）", "Warlock")
        ];

        public IReadOnlyList<ParagonBoardStep> GetBoardsForClass(string classId) => classId.ToLowerInvariant() switch
        {
            "barb" =>
            [
                new(1, "barb-b1", "第 1 盘 · 初始面板", "Board 1 · Starter", "统帅（战吼冷却）", "Marshal", "无（直奔插槽与出口）", "先点主属性直达雕文槽插「统帅」，优先升 15 级覆盖周围力量节点，解决战吼断档。", 46),
                new(2, "barb-b2", "第 2 盘 · 战争使者", "Board 2 · Warbringer", "愤怒（暴击回怒）", "Wrath", "战争使者（耗怒获强固）", "旋转使传奇节点靠近入口，点出传奇节点+最大生命稀有群，插「愤怒」。", 46),
                new(3, "barb-b3", "第 3 盘 · 屠戮者", "Board 3 · Decimator", "支配（压制独立乘区）", "Dominate", "屠戮者（易伤独立增伤）", "优先拿易伤与最大生命稀有节点，插「支配」拉满压制乘区。", 46),
                new(4, "barb-b4", "第 4 盘 · 碎骨者", "Board 4 · Bone Breaker", "挑战者（精英增伤）", "Challenger", "碎骨者（每 12 秒必压制）", "点完传奇节点直奔雕文槽插「挑战者」，顺路吃满护甲/全抗。", 46),
                new(5, "barb-b5", "第 5 盘 · 无瑕技艺", "Board 5 · Flawless Technique", "粉碎者（双手锤暴伤）", "Crusher", "无瑕技艺（单手/暴击叠加）", "收尾盘专拿暴击伤害与最大生命，插「粉碎者」冲 46 级。", 46)
            ],
            "druid" =>
            [
                new(1, "druid-b1", "第 1 盘 · 初始面板", "Board 1 · Starter", "领地（近战减伤+增伤）", "Territorial", "无", "最快路径直插「领地」，开荒硬度立刻起飞。", 46),
                new(2, "druid-b2", "第 2 盘 · 雷霆打击", "Board 2 · Thunderstruck", "电刑（闪电乘区）", "Electrocution", "雷霆打击（风暴伤按近/远伤缩放）", "核心质变盘！必点传奇节点与所有风暴/意力稀有群，插「电刑」。", 46),
                new(3, "druid-b3", "第 3 盘 · 先祖指引", "Board 3 · Ancestral Guidance", "守护者（全属性/伤害）", "Keeper", "先祖指引（耗灵 75 增伤 40%）", "点传奇节点获得常驻 40% 独立增伤，顺路吃最大生命。", 46),
                new(4, "druid-b4", "第 4 盘 · 生存本能", "Board 4 · Survival Instincts", "灵魂（暴伤独立乘区）", "Spirit", "生存本能（熊/高血量独立增伤）", "大灾变/压制必点，拉高全盘生命和意力。", 46),
                new(5, "druid-b5", "第 5 盘 · 恶念", "Board 5 · Heightened Malice", "人类 / 狼人专属雕文", "Human / Werewolf", "恶念（周围中毒独立增伤）", "收尾拿毒伤联动乘区，把 5 颗雕文全升 46 级。", 46)
            ],
            "necro" =>
            [
                new(1, "necro-b1", "第 1 盘 · 初始面板", "Board 1 · Starter", "牺牲（献祭独立乘区）", "Sacrificial", "无", "血潮流第一颗必插「牺牲」，先升 15 级吃满范围智力节点。", 46),
                new(2, "necro-b2", "第 2 盘 · 血浴", "Board 2 · Bloodbath", "支配（压制核心）", "Dominate", "血浴（压制伤害大幅提升）", "优先拿传奇节点 + 所有最大生命稀有节点，插「支配」。", 46),
                new(3, "necro-b3", "第 3 盘 · 鲜血饮者", "Board 3 · Blood Begets Blood", "吸收者（血量+压制）", "Imbiber", "鲜血饮者（拾血球叠独立增伤）", "必点传奇节点！血潮满地血球直接常驻满层增伤。", 46),
                new(4, "necro-b4", "第 4 盘 · 枯萎", "Board 4 · Wither", "本质（暴伤核心）", "Essence", "枯萎（暗影/凋零独立乘区）", "点完雕文槽与抗性节点，补足暴击伤害乘区。", 46),
                new(5, "necro-b5", "第 5 盘 · 接骨", "Board 5 · Bone Graft", "放大（诅咒增伤）", "Amplify", "接骨（精魂/伤害增益）", "收尾插「放大」吃衰老诅咒全覆盖独立增伤。", 46)
            ],
            "rogue" =>
            [
                new(1, "rogue-b1", "第 1 盘 · 初始面板", "Board 1 · Starter", "战斗（核心暴伤）", "Combat", "无", "直奔雕文槽插「战斗」，拉满敏捷与核心技能暴伤。", 46),
                new(2, "rogue-b2", "第 2 盘 · 卑劣手段", "Board 2 · Cheap Shot", "伏击者（陷阱/控制乘区）", "Ambush", "卑劣手段（控场独立增伤）", "速刷清图核心盘，点出传奇节点+周围敏捷节点。", 46),
                new(3, "rogue-b3", "第 3 盘 · 致命伏击", "Board 3 · Deadly Ambush", "灵巧（敏捷+减伤）", "Versatile", "致命伏击（受陷阱敌人暴伤加成）", "死亡陷阱/刀锋必点，大幅放大爆发期数字。", 46),
                new(4, "rogue-b4", "第 4 盘 · 不留活口", "Board 4 · No Witnesses", "剔除（易伤乘区）", "Exploit", "不留活口（大招期间高额独立增伤）", "配合预备专精无缝刷大招，吃满传奇节点增益。", 46),
                new(5, "rogue-b5", "第 5 盘 · 诡诈交易", "Board 5 · Tricks of the Trade", "诡诈（冷却与能量）", "Devious", "诡诈交易（射手/割喉交替增伤）", "最后补齐移速、全抗与冷却雕文，冲 46 级。", 46)
            ],
            "spiritborn" =>
            [
                new(1, "sb-b1", "第 1 盘 · 初始面板", "Board 1 · Starter", "巨像（每层决心独立增伤）", "Colossal", "无", "灵巫最超模雕文「巨像」第一颗必插并优先升 15→46 级！", 46),
                new(2, "sb-b2", "第 2 盘 · 粘性护盾", "Board 2 · Viscous Shield", "充能（屏障生成）", "Hubris / Fulminate", "粘性护盾（按最大生命屏障增伤）", "核心伤害引擎！点满传奇节点与所有最大生命+屏障节点。", 46),
                new(3, "sb-b3", "第 3 盘 · 消耗之力", "Board 3 · Sapping", "利爪（核心乘区）", "Talon", "消耗之力（回精力 + 独立增伤）", "确保克佩莱克之杖每发飞羽满精力触发必暴压制！", 46),
                new(4, "sb-b4", "第 4 盘 · 揭示", "Board 4 · Revealing", "灵魂（暴伤乘区）", "Spirit", "揭示（暴击击倒/易伤增伤）", "拿全盘暴伤与敏捷稀有群，极大提高压制暴击上限。", 46),
                new(5, "sb-b5", "第 5 盘 · 融合", "Board 5 · Convergence", "骄傲（独立终伤）", "Outmatch", "融合（多元素加成汇总乘区）", "终局收尾盘，补满全抗与 5 颗 46 级传奇雕文。", 46)
            ],
            "paladin" =>
            [
                new(1, "pal-b1", "第 1 盘 · 初始面板", "Board 1 · Starter", "圣盾（格挡转伤害）", "Bulwark", "无", "优先直插「圣盾」，立刻把高格挡转化为独立伤害。", 46),
                new(2, "pal-b2", "第 2 盘 · 圣光裁决", "Board 2 · Holy Judgment", "正义（神圣伤害乘区）", "Righteous", "圣光裁决（祝福之锤独立增伤）", "旋转使传奇节点贴近入口，顺路拿全神圣伤害稀有节点。", 46),
                new(3, "pal-b3", "第 3 盘 · 不屈堡垒", "Board 3 · Unyielding Bastion", "坚毅（护甲与减伤）", "Resolute", "不屈堡垒（格挡后强固+减冷却）", "稳刷折磨 IV 炼狱魔潮的核心硬度盘。", 46),
                new(4, "pal-b4", "第 4 盘 · 炽热誓言", "Board 4 · Zealous Oath", "狂热（攻速乘区）", "Zeal", "炽热誓言（灵气覆盖独立增伤）", "配合狂热灵气把祝福之锤出手速度拉到档位上限。", 46),
                new(5, "pal-b5", "第 5 盘 · 天堂圣怒", "Board 5 · Heaven's Fury", "裁决（精英终伤）", "Judgement", "天堂圣怒（大招期间双倍圣光伤害）", "终局冲层收尾，补足全抗和 46 级传奇雕文半径。", 46)
            ],
            "warlock" =>
            [
                new(1, "wl-b1", "第 1 盘 · 初始面板", "Board 1 · Starter", "灾厄（持续伤独立乘区）", "Bane", "无", "第一盘优先直奔雕文槽插「灾厄」，吃满智力节点。", 46),
                new(2, "wl-b2", "第 2 盘 · 狱火蔓延", "Board 2 · Hellfire Spread", "暗影（暗影持续伤）", "Shadow", "狱火蔓延（诅咒传染自动引爆）", "开荒清狂潮神器盘，必点传奇节点与范围加成。", 46),
                new(3, "wl-b3", "第 3 盘 · 血肉契约", "Board 3 · Blood Pact", "契约（冷却与护盾）", "Pact", "血肉契约（恶魔护盾转化为独立增伤）", "兼顾高生存与高输出的核心中盘。", 46),
                new(4, "wl-b4", "第 4 盘 · 深渊收割", "Board 4 · Abyssal Harvest", "灵魂（暴击/引爆伤）", "Soul", "深渊收割（多重诅咒叠加独立乘区）", "大幅提升对首领单体秒伤。", 46),
                new(5, "wl-b5", "第 5 盘 · 终末湮灭", "Board 5 · Oblivion", "湮灭（精英与首领终伤）", "Oblivion", "终末湮灭（高阶诅咒暴击增幅）", "终局冲层收尾，5 雕文全 46 级毕业。", 46)
            ],
            _ => // Sorcerer default
            [
                new(1, "sorc-b1", "第 1 盘 · 初始面板", "Board 1 · Starter", "毁灭（暴伤核心）", "Destruction", "无（直奔雕文槽与出口）", "先点智力直插「毁灭」，优先升 15 级扩大半径吃满敏捷/智力。", 46),
                new(2, "sorc-b2", "第 2 盘 · 召唤大师", "Board 2 · Conjuration Mastery", "召唤师（召唤魔法独立增伤）", "Conjurer", "召唤大师（每个召唤物叠加移速/伤害）", "闪电矛/九头蛇第一质变盘！必点传奇节点并插「召唤师」。", 46),
                new(3, "sorc-b3", "第 3 盘 · 元素召唤师", "Board 3 · Elemental Summoner", "元素师（非物理独立乘区）", "Elementalist", "元素召唤师（按冰火电总伤缩放）", "拿全盘非物理伤害与最大生命稀有节点，插「元素师」。", 46),
                new(4, "sorc-b4", "第 4 盘 · 灼热高温", "Board 4 · Searing Heat", "火焰/电击（燃烧或暴击乘区）", "Flamefeeder / Tactician", "灼热高温（暴击大幅提升燃烧/暴伤）", "点完传奇节点与稀有暴伤群，把冷却和蓝耗压顺滑。", 46),
                new(5, "sorc-b5", "第 5 盘 · 冰冷命运", "Board 5 · Frigid Fate", "战术家（防御技能后增伤）", "Tactician", "冰冷命运（对易伤独立增伤最高 60%）", "终局核心独立乘区盘！吃满传奇节点并冲 5 颗 46 级雕文。", 46)
            ]
        };

        private void Load()
        {
            lock (_sync)
            {
                if (!File.Exists(_progressPath))
                {
                    _state = new ParagonProgressState();
                    return;
                }
                try
                {
                    var loaded = JsonSerializer.Deserialize<ParagonProgressState>(File.ReadAllText(_progressPath), JsonOptions);
                    _state = loaded ?? new ParagonProgressState();
                    _state.CompletedBoardIds = new HashSet<string>(_state.CompletedBoardIds ?? new(), StringComparer.OrdinalIgnoreCase);
                    _state.Glyph46BoardIds = new HashSet<string>(_state.Glyph46BoardIds ?? new(), StringComparer.OrdinalIgnoreCase);
                }
                catch
                {
                    _state = new ParagonProgressState();
                }
            }
        }

        private void SaveAndNotify()
        {
            string json;
            lock (_sync)
            {
                _state.UpdatedAt = DateTimeOffset.UtcNow;
                json = JsonSerializer.Serialize(_state, JsonOptions);
            }

            try
            {
                string full = Path.GetFullPath(_progressPath);
                string? dir = Path.GetDirectoryName(full);
                if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                string tmp = $"{full}.{Guid.NewGuid():N}.tmp";
                File.WriteAllText(tmp, json);
                File.Move(tmp, full, overwrite: true);
            }
            catch { }

            StateChanged?.Invoke(this, EventArgs.Empty);
        }
    }
}
