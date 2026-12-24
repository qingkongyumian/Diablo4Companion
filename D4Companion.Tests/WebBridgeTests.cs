using D4Companion.Entities;
using D4Companion.Interfaces;
using D4Companion.Helpers;
using D4Companion.Services;
using D4Companion.WebBridge;
using D4Companion.WebBridge.Handlers;
using Microsoft.Extensions.Logging.Abstractions;
using System.Text.Json;

namespace D4Companion.Tests;

[TestFixture]
public class WebBridgeTests
{
    [Test]
    public void D2CoreStagesWithSameNameSurviveRenameAndReorder()
    {
        var first = new D2CoreBuildDataVariantJson { Name = "终局", Gear = new() { ["helm"] = new() { Key = "first" } } };
        var second = new D2CoreBuildDataVariantJson { Name = "终局", Gear = new() { ["helm"] = new() { Key = "second" } } };
        var build = new D2CoreBuild { Data = new() { Variants = [first, second] } };

        var initial = BuildsHubRpcHandler.D2CoreStageIds(build);
        Assert.That(initial[first], Is.Not.EqualTo(initial[second]));
        first.Name = "终局 · 已改名";
        build.Data.Variants.Reverse();
        Assert.That(BuildsHubRpcHandler.D2CoreStageIds(build), Is.EquivalentTo(initial));
    }

    [Test]
    public void LegacyInfinityBuildPrefersSourceSlugClassToSharedAffixes()
    {
        var preset = new AffixPreset
        {
            SourceSite = "InfinityBuilds",
            SourceBuildId = "https://infinitybuilds.gg/en/builds/example-spiritborn-vAB2c3aMt2",
            Name = "Rogue keyword in a renamed Spiritborn plan"
        };
        Assert.That(PaperdollArtCache.DetectClass(preset).D2CoreKey, Is.EqualTo("Spiritborn"));
    }

    [TestCase("Item_Gem_Topaz_09", "weapon", "无瑕的赫拉迪姆黄宝石", "x32% 闪电伤害增倍")]
    [TestCase("Item_Gem_Topaz_09", "offhand", "无瑕的赫拉迪姆黄宝石", "x32% 闪电伤害增倍")]
    [TestCase("Item_Gem_Topaz_09", "helm", "无瑕的赫拉迪姆黄宝石", "+150 点智力")]
    [TestCase("Item_Gem_Topaz_09", "amulet", "无瑕的赫拉迪姆黄宝石", "+4,375 点闪电抗性")]
    [TestCase("Item_Gem_Ruby_09", "weapon", "无瑕的赫拉迪姆红宝石", "x32% 火焰与神圣伤害增倍")]
    [TestCase("Item_Gem_Ruby_09", "ring2", "无瑕的赫拉迪姆红宝石", "+4,375 点火焰抗性")]
    [TestCase("Item_Gem_Diamond_09", "helm", "无瑕的赫拉迪姆钻石", "+50 点全属性")]
    [TestCase("Item_Gem_Diamond_09", "ring1", "无瑕的赫拉迪姆钻石", "+625 点全元素抗性")]
    [TestCase("Item_Gem_Topaz_04", "weapon", "黄宝石", "x18% 闪电伤害增倍")]
    [TestCase("Item_Gem_Topaz_07", "offhand", "巨型黄宝石", "x24% 闪电伤害增倍")]
    [TestCase("Item_Gem_Topaz_08", "helm", "赫拉迪姆黄宝石", "+120 点智力")]
    [TestCase("Item_Gem_Topaz_10", "weapon", "Item_Gem_Topaz_10", "当前目录未提供此镶嵌效果")]
    public void GemUsesItsExactGradeAndSocketCategory(string key, string slot, string name, string effect) =>
        Assert.That(BuildsRpcHandler.DescribeGemSocket(key, slot), Is.EqualTo((name, effect)));

    [TestCase("Starting Board ", "Sorcerer", false, "开始")]
    [TestCase("Static Surge ", "Sorcerer", false, "静电奔涌")]
    [TestCase("warlock-greater-hex", "Warlock", false, "强力妖术")]
    [TestCase("warlock-death-aura", "Warlock", true, "死亡光环")]
    [TestCase("Rare_010_Dexterity_Main", "Sorcerer", true, "战术家")]
    [TestCase("warlock-unknown ", "Warlock", true, "warlock-unknown ")]
    [TestCase("warlock-dominion", "Rogue", false, "warlock-dominion")]
    public void ImportedParagonUsesExactCatalogNames(string raw, string classKey, bool glyph, string expected) =>
        Assert.That(BuildsRpcHandler.ImportedParagonName(raw, classKey, glyph), Is.EqualTo(expected));

    [Test]
    public void AmbiguousParagonNamesRequireId()
    {
        var names = BuildsRpcHandler.BuildNameIndex([("a", "Shared"), ("b", "Shared")], [("a", "甲"), ("b", "乙")]);
        Assert.That(names.ContainsKey("Shared"), Is.False);
        Assert.That(names["b"], Is.EqualTo("乙"));
    }

    [TestCase("578784", "惩戒之威能（旧版）")]
    [TestCase("578858", "寒冰炼金师的威能（旧版）")]
    [TestCase("578864", null)]
    public void LegacyAspectsUseExactHistoricalSno(string sno, string? expected) =>
        Assert.That(BuildsRpcHandler.LegacyAspectName(sno, true), Is.EqualTo(expected));

    [TestCase("8", "#% 冷却时间缩减", "8%")]
    [TestCase("8%", "+#% 移动速度", "8%")]
    [TestCase("392", "+# 点全元素抗性", "392")]
    [TestCase("5", "提高 #% 持续 # 秒", "5")]
    [TestCase(null, "#% 冷却时间缩减", null)]
    public void ImportedValuesUseOnlyExplicitUnits(string? value, string template, string? expected) =>
        Assert.That(BuildsRpcHandler.FormatImportedValue(value, template), Is.EqualTo(expected));

    [Test]
    public void ImportedUniqueUsesOnlyItsOwnSourceIconAndPrefersLocalCache()
    {
        const string url = "https://cdn.mobalytics.gg/assets/diablo-4/icons/uniqueitems/night-terror.webp?v1";
        const string cached = "https://assets.d4c.local/D4Art/uniqueItem/Amulet.png";
        var gear = new ImportedGear { Unique = true, SourceItemId = "night-terror", SourceIconUrl = url };
        Assert.That(BuildsRpcHandler.ResolveImportedIcon(gear, ""), Is.EqualTo(url));
        Assert.That(BuildsRpcHandler.ResolveImportedIcon(gear, cached), Is.EqualTo(cached));
        gear.SourceItemId = "other";
        Assert.That(BuildsRpcHandler.ResolveImportedIcon(gear, ""), Is.Empty);
    }

    [Test]
    public void MobalyticsTemperCanAlsoBeGreater()
    {
        var variant = JsonSerializer.Deserialize<MobalyticsBuildDataBuildVariantJson>("""
            {"genericBuilder":{"slots":[{"gameSlotSlug":"ring-2","gameEntity":{"type":"aspects",
              "modifiers":{"temperingStats":[{"id":"worldly-endurance-maximum-life","isGreater":true}]}}}]}}
            """)!;
        var row = BuildsManagerMobalytics.GetAllAffixes(variant, "ring-2").Single();
        Assert.That(row.SlotKey, Is.EqualTo("ring2"));
        Assert.That(row.IsGreater && row.IsTempered, Is.True);
    }

    [Test]
    public void D4BuildsClassInSourceIdTakesPriorityOverAnAspectPrefix()
    {
        var preset = new AffixPreset
        {
            SourceSite = "D4Builds", SourceBuildId = "ball-lightning-sorcerer-endgame",
            ItemAspects = [new() { Id = "legendary_barb_005_x2" }]
        };
        Assert.That(PaperdollArtCache.DetectClass(preset).ChineseName, Is.EqualTo("巫师"));
    }

    [TestCase("spiritborn", "灵巫")]
    [TestCase("warlock", "术士")]
    public void ImportedClassOverridesNameEvenWithoutGear(string sourceClass, string expected)
    {
        var preset = new AffixPreset { Name = "Sorc", SourceClass = sourceClass, ImportedEquipment = new() };
        Assert.That(PaperdollArtCache.DetectClass(preset).ChineseName, Is.EqualTo(expected));
    }

    [Test]
    public void MobalyticsSkipsOnlyUnlistedSharedPlanAlongsideNamedStages()
    {
        var document = JsonSerializer.Deserialize<MobalyticsBuildUserGeneratedDocumentByIdDataJson>("""
            {"data":{"name":"Build","buildVariants":{"values":[
              {"id":"10"},{"id":"no-variant-id","genericBuilder":{"slots":null},"warPlan":{}}
            ]}},"content":[{"__typename":"NgfDocumentCmWidgetContentVariantsV1",
              "data":{"childrenVariants":[{"id":"10","title":"Starter"}]}}]}
            """)!;
        string[] Names() => BuildsManagerMobalytics.SelectVariants(document).Select(v => v.Name).ToArray();
        Assert.That(Names(), Is.EqualTo(new[] { "Starter" }));
        document.Data.BuildVariants.values[1].GenericBuilder.Slots = [new()];
        Assert.That(Names(), Is.EqualTo(new[] { "Starter", "Build" }));
        document.Content.Clear();
        document.Data.BuildVariants.values.RemoveAt(0);
        Assert.That(Names(), Is.EqualTo(new[] { "Build" }));
    }

    [TestCase("提高 #%，持续 # 秒", "", true, "提高 （数值未提供）%，持续 （数值未提供） 秒")]
    [TestCase("提高 #%", "提高 [7.5 - 10.0]%[x]", true, "提高 [7.5 - 10.0]%[x]")]
    [TestCase("", "提高 [20 - 40]%。当前加成: -[40.0 - 20.0]%", true, "提高 [20 - 40]%。当前加成: 数值未提供")]
    [TestCase("提高 8%", "提高 [7 - 10]%", true, "提高 8%")]
    [TestCase("Gain #%", "提高 10%", false, "Gain (value unavailable)%")]
    public void ImportedEffectsPreserveValuesAndMarkMissingRolls(string template, string catalog, bool chinese, string expected) =>
        Assert.That(BuildsRpcHandler.FormatImportedEffect(template, catalog, chinese), Is.EqualTo(expected));

    [Test]
    public void MaxrollReadsLegacyBoardArray()
    {
        var step = JsonSerializer.Deserialize<MaxrollBuildDataParagonStep>("""{"data":[{"id":"A"}]}""");
        Assert.That(step!.Data.Boards.Single().Id, Is.EqualTo("A"));
    }

    [TestCase(25, true, 0, 1.5)]
    [TestCase(25, false, 1, 1.75)]
    [TestCase(25, true, 1, 2.0)]
    public void ItemRollBonusesAreAdditive(int quality, bool greater, int tier, double expected) =>
        Assert.That(D2CoreCatalogCache.AffixMultiplier(quality, greater, tier), Is.EqualTo(expected));

    [TestCase(false, "8.3")]
    [TestCase(true, "8.2")]
    public void ModifiedRollNormalizesOnlyTheItemValue(bool range, string expected) =>
        Assert.That(D2CoreCatalogCache.FormatRollNumber(0.03 * 2.75, true, range, false, true, true), Is.EqualTo(expected));

    [Test]
    public void IntegerRollFloorsBeforeUnitConversion() =>
        Assert.That(D2CoreCatalogCache.FormatRollNumber(15.75, false, false, true, true, false), Is.EqualTo("1500"));

    [Test]
    public void MythicConversionOnlyChangesUniqueRandomRolls()
    {
        const string effect = "{c_unique}获得 {c_random}[5.0 - 7.5]%[x]{/c}，消耗 {c_number}30%{/c}，持续 6 秒{/c}";
        Assert.That(D2CoreCatalogCache.FormatItemEffect(effect, true), Is.EqualTo("获得 9.8%[x]，消耗 30%，持续 6 秒"));
        Assert.That(D2CoreCatalogCache.FormatItemEffect(effect, false), Does.Contain("[5.0 - 7.5]"));
        Assert.That(D2CoreCatalogCache.FormatItemEffect(effect.Replace("c_unique", "c_mythic"), true), Does.Contain("[5.0 - 7.5]"));
    }

    private sealed class FakeWindowController : IWebShellWindowController
    {
        public string StartRoute { get; set; } = "/__gallery";
        public string WebViewVersion { get; set; } = "134.0.3124.93";
        public bool IsMaximized { get; set; }
        public bool MinimizeCalled { get; private set; }
        public bool CloseCalled { get; private set; }
        public bool StartDragCalled { get; private set; }

        public WindowStateDto GetState() => new(IsMaximized, false, 1400, 860);

        public WindowStateDto Minimize()
        {
            MinimizeCalled = true;
            return GetState();
        }

        public WindowStateDto ToggleMaximize()
        {
            IsMaximized = !IsMaximized;
            return GetState();
        }

        public void CloseWindow() => CloseCalled = true;

        public void StartDrag() => StartDragCalled = true;
    }

    [Test]
    public void StartupOptionsParseSupportsWebUiAndLegacyWpfPrecedence()
    {
        var def = AppStartupOptions.Parse([], _ => null);
        Assert.That(def.UseWebUi, Is.True);
        Assert.That(def.StartRoute, Is.EqualTo("/"));
        Assert.That(def.DevServerUrl, Is.Null);

        var envDisabled = AppStartupOptions.Parse([], key => key == "D4C_WEB_UI" ? "0" : null);
        Assert.That(envDisabled.UseWebUi, Is.False);

        var webUi = AppStartupOptions.Parse(["--web-ui", "--gallery"], _ => null);
        Assert.That(webUi.UseWebUi, Is.True);
        Assert.That(webUi.StartRoute, Is.EqualTo("/__gallery"));

        var legacyOverride = AppStartupOptions.Parse(
            ["--web-ui", "--legacy-wpf"],
            key => key == "D4C_WEB_UI" ? "1" : null);
        Assert.That(legacyOverride.UseWebUi, Is.False);

        var envDev = AppStartupOptions.Parse(
            ["--route", "builds"],
            key => key switch
            {
                "D4C_WEB_UI" => "true",
                "D4C_WEB_DEV_URL" => "http://localhost:5173/",
                _ => null
            });
        Assert.That(envDev.UseWebUi, Is.True);
        Assert.That(envDev.StartRoute, Is.EqualTo("/builds"));
        Assert.That(envDev.DevServerUrl, Is.EqualTo("http://localhost:5173"));
    }

    [Test]
    public async Task RpcDispatcherHandlesSuccessAndStructuredErrors()
    {
        var dispatcher = new WebRpcDispatcher(NullLogger<WebRpcDispatcher>.Instance);
        dispatcher.RegisterSync("math.add", p =>
        {
            int a = p?.GetProperty("a").GetInt32() ?? 0;
            int b = p?.GetProperty("b").GetInt32() ?? 0;
            return new { sum = a + b };
        });
        dispatcher.Register("fail.custom", (_, _) => throw new WebRpcException("CUSTOM_ERR", "Boom"));
        dispatcher.Register("fail.boom", (_, _) => throw new InvalidOperationException("Unhandled"));

        string okJson = await dispatcher.DispatchJsonAsync("""{"id":7,"method":"math.add","params":{"a":3,"b":4}}""");
        using (var okDoc = JsonDocument.Parse(okJson))
        {
            Assert.That(okDoc.RootElement.GetProperty("id").GetInt32(), Is.EqualTo(7));
            Assert.That(okDoc.RootElement.GetProperty("result").GetProperty("sum").GetInt32(), Is.EqualTo(7));
        }

        string missingJson = await dispatcher.DispatchJsonAsync("""{"id":8,"method":"nope.call"}""");
        using (var missingDoc = JsonDocument.Parse(missingJson))
        {
            Assert.That(missingDoc.RootElement.GetProperty("id").GetInt32(), Is.EqualTo(8));
            Assert.That(missingDoc.RootElement.GetProperty("error").GetProperty("code").GetString(), Is.EqualTo(WebRpcErrorCodes.MethodNotFound));
        }

        string badJson = await dispatcher.DispatchJsonAsync("{not-json");
        using (var badDoc = JsonDocument.Parse(badJson))
        {
            Assert.That(badDoc.RootElement.GetProperty("error").GetProperty("code").GetString(), Is.EqualTo(WebRpcErrorCodes.InvalidRequest));
        }

        string customErrJson = await dispatcher.DispatchJsonAsync("""{"id":9,"method":"fail.custom"}""");
        using (var customDoc = JsonDocument.Parse(customErrJson))
        {
            Assert.That(customDoc.RootElement.GetProperty("error").GetProperty("code").GetString(), Is.EqualTo("CUSTOM_ERR"));
            Assert.That(customDoc.RootElement.GetProperty("error").GetProperty("message").GetString(), Is.EqualTo("Boom"));
        }

        string internalJson = await dispatcher.DispatchJsonAsync("""{"id":10,"method":"fail.boom"}""");
        using (var internalDoc = JsonDocument.Parse(internalJson))
        {
            Assert.That(internalDoc.RootElement.GetProperty("error").GetProperty("code").GetString(), Is.EqualTo(WebRpcErrorCodes.InternalError));
        }
    }

    [Test]
    public async Task AppRpcHandlerProvidesBootstrapWindowControlsAndUrlValidation()
    {
        var settingsManager = new SettingsManager
        {
            Settings = new SettingsD4
            {
                SelectedAppLanguage = "zh-CN",
                SelectedAffixLanguage = "zhCN",
                SelectedAffixPreset = "S16 飞羽灵巫",
                DebugMode = true
            }
        };
        IAffixManager affixManager = new AffixManager(NullLogger<AffixManager>.Instance, settingsManager);
        var windowController = new FakeWindowController();
        string? launchedTarget = null;

        var dispatcher = new WebRpcDispatcher(NullLogger<WebRpcDispatcher>.Instance);
        var handler = new AppRpcHandler(settingsManager, affixManager, windowController, target =>
        {
            launchedTarget = target;
            return true;
        });
        handler.RegisterAll(dispatcher);

        string bootstrapRaw = await dispatcher.DispatchJsonAsync("""{"id":1,"method":"app.getBootstrap"}""");
        using (var doc = JsonDocument.Parse(bootstrapRaw))
        {
            var result = doc.RootElement.GetProperty("result");
            Assert.That(result.GetProperty("appLanguage").GetString(), Is.EqualTo("zh-CN"));
            Assert.That(result.GetProperty("affixLanguage").GetString(), Is.EqualTo("zhCN"));
            Assert.That(result.GetProperty("theme").GetString(), Is.EqualTo("obsidian-dark"));
            Assert.That(result.GetProperty("isWebViewHost").GetBoolean(), Is.True);
            Assert.That(result.GetProperty("startRoute").GetString(), Is.EqualTo("/__gallery"));
            Assert.That(result.GetProperty("virtualHosts").GetProperty("app").GetString(), Is.EqualTo("https://app.d4c.local"));
            Assert.That(result.GetProperty("virtualHosts").GetProperty("assets").GetString(), Is.EqualTo("https://assets.d4c.local"));
            Assert.That(result.GetProperty("virtualHosts").GetProperty("static").GetString(), Is.EqualTo("https://static.d4c.local"));
        }

        string maxRaw = await dispatcher.DispatchJsonAsync("""{"id":2,"method":"app.windowControl","params":{"action":"toggleMaximize"}}""");
        using (var doc = JsonDocument.Parse(maxRaw))
        {
            Assert.That(doc.RootElement.GetProperty("result").GetProperty("isMaximized").GetBoolean(), Is.True);
        }

        await dispatcher.DispatchJsonAsync("""{"id":3,"method":"app.windowControl","params":{"action":"minimize"}}""");
        await dispatcher.DispatchJsonAsync("""{"id":4,"method":"app.windowControl","params":{"action":"startDrag"}}""");
        await dispatcher.DispatchJsonAsync("""{"id":5,"method":"app.windowControl","params":{"action":"close"}}""");
        Assert.That(windowController.MinimizeCalled, Is.True);
        Assert.That(windowController.StartDragCalled, Is.True);
        Assert.That(windowController.CloseCalled, Is.True);

        string badActionRaw = await dispatcher.DispatchJsonAsync("""{"id":6,"method":"app.windowControl","params":{"action":"invalid"}}""");
        using (var doc = JsonDocument.Parse(badActionRaw))
        {
            Assert.That(doc.RootElement.GetProperty("error").GetProperty("code").GetString(), Is.EqualTo(WebRpcErrorCodes.InvalidParams));
        }

        string badUriRaw = await dispatcher.DispatchJsonAsync("""{"id":7,"method":"app.openExternal","params":{"url":"file:///C:/Windows/win.ini"}}""");
        using (var doc = JsonDocument.Parse(badUriRaw))
        {
            Assert.That(doc.RootElement.GetProperty("error").GetProperty("code").GetString(), Is.EqualTo(WebRpcErrorCodes.InvalidParams));
        }

        string okUriRaw = await dispatcher.DispatchJsonAsync("""{"id":8,"method":"app.openExternal","params":{"url":"https://www.d2core.com"}}""");
        using (var doc = JsonDocument.Parse(okUriRaw))
        {
            Assert.That(doc.RootElement.GetProperty("result").GetProperty("opened").GetString(), Is.EqualTo("https://www.d2core.com/"));
            Assert.That(launchedTarget, Is.EqualTo("https://www.d2core.com/"));
        }
    }

    [Test]
    public void EventPublisherSerializesAndThrottlesEvents()
    {
        var sent = new List<string>();
        using var publisher = new WebEventPublisher(json => sent.Add(json), action => action());

        publisher.Publish("window.stateChanged", new { isMaximized = true });
        Assert.That(sent, Has.Count.EqualTo(1));
        using (var doc = JsonDocument.Parse(sent[0]))
        {
            Assert.That(doc.RootElement.GetProperty("event").GetString(), Is.EqualTo("window.stateChanged"));
            Assert.That(doc.RootElement.GetProperty("data").GetProperty("isMaximized").GetBoolean(), Is.True);
        }

        publisher.PublishThrottled("ocr.telemetry", new { ms = 12 }, TimeSpan.FromSeconds(10));
        publisher.PublishThrottled("ocr.telemetry", new { ms = 14 }, TimeSpan.FromSeconds(10));
        Assert.That(sent, Has.Count.EqualTo(2));

        publisher.Dispose();
        publisher.Publish("window.stateChanged", new { isMaximized = false });
        Assert.That(sent, Has.Count.EqualTo(2));
    }

    private sealed class FakeBuildsManagerD2Core : IBuildsManagerD2Core
    {
        public List<D2CoreBuild> D2CoreBuilds { get; set; } = [];
        public bool CreatePresetCalled { get; private set; }

        public void CreatePresetFromD2CoreBuild(D2CoreBuild d2CoreBuild, string buildNameOriginal, string buildName)
        {
            CreatePresetCalled = true;
        }

        public AffixPreset BuildVariantPreset(D2CoreBuild build, D2CoreBuildDataVariantJson variant, string name)
            => new() { Name = name, SourceSite = "D2Core", SourceBuildId = build.Id, SourceVariantName = variant.Name };

        public bool ImportPlannerResponse(string id, string json, Func<object, bool>? acceptUpdate = null) => throw new NotSupportedException();
        public void DownloadD2CoreBuild(string buildIdD2Core) { }
        public void RemoveD2CoreBuild(string buildId) { }
    }

    [Test]
    public async Task Phase1PresetsBuildsAndSnapshotHandlersWorkEndToEnd()
    {
        string tempDir = Path.Combine(Path.GetTempPath(), $"d4c-webbridge-{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);
        try
        {
            var settingsManager = new SettingsManager
            {
                Settings = new SettingsD4
                {
                    SelectedAppLanguage = "zh-CN",
                    SelectedAffixLanguage = "zhCN",
                    SelectedAffixPreset = "TestBuild - V1"
                }
            };
            IAffixManager affixManager = new AffixManager(NullLogger<AffixManager>.Instance, settingsManager);
            affixManager.AffixPresets.Clear();
            affixManager.AffixPresets.Add(new AffixPreset
            {
                Name = "TestBuild - V1",
                SourceSite = "D2Core",
                SourceBuildId = "B1",
                SourceVariantName = "V1",
                ItemAffixes =
                [
                    new ItemAffix { Id = "Affix_Int", Type = "Helm" },
                    new ItemAffix { Id = "Affix_Dex", Type = "Ranged" }
                ]
            });
            affixManager.AffixPresets.Add(new AffixPreset
            {
                Name = "TestBuild - V2",
                SourceSite = "D2Core",
                SourceBuildId = "B1",
                SourceVariantName = "V2"
            });

            using var snapshotService = new CharacterSnapshotService(
                affixManager,
                Path.Combine(tempDir, "CharacterSnapshot.json"));
            snapshotService.UpsertSlot(new EquippedItemSnapshot
            {
                SlotKey = "helm",
                ItemType = "Helm",
                ItemRarity = "Legendary",
                ItemPower = 800,
                Affixes = [new SnapshotAffix { Id = "Affix_Int", DisplayName = "智力", Value = 120 }]
            });

            var buildsManager = new FakeBuildsManagerD2Core
            {
                D2CoreBuilds =
                [
                    new D2CoreBuild
                    {
                        Id = "B1",
                        Name = "TestBuild",
                        Data = new D2CoreBuildDataJson
                        {
                            Id = "B1",
                            Title = "TestBuild",
                            Char = "Sorcerer",
                            PublishedGuide = new D2CoreBuildGuideJson
                            {
                                Sections = [new D2CoreBuildGuideSectionJson { Id = "g1", Title = "总览", Scope = "build", Content = "<p>核心攻略</p>" }]
                            },
                            Variants =
                            [
                                new D2CoreBuildDataVariantJson
                                {
                                    Name = "V1",
                                    Gear = new Dictionary<string, D2CoreBuildVariantGearJson>
                                    {
                                        ["0"] = new D2CoreBuildVariantGearJson
                                        {
                                            ItemType = "Helm",
                                            Type = "legendary",
                                            Name = "测试头盔威能",
                                            ItemPower = 900,
                                            Quality = 25,
                                            Core = true,
                                            Sockets =
                                            [
                                                new D2CoreBuildVariantGearSocketJson
                                                {
                                                    Type = "gem",
                                                    Key = "Item_Gem_Topaz_09",
                                                    Icon = JsonDocument.Parse("373023885").RootElement
                                                }
                                            ],
                                            Mods = [new D2CoreBuildVariantGearModJson { Name = "Intelligence", Value = 140, Greater = true, CritLevel = 3 }]
                                        }
                                    },
                                    Paragon = new Dictionary<string, D2CoreBuildDataVariantParagonJson>
                                    {
                                        ["Paragon_Sorc_00"] = new D2CoreBuildDataVariantParagonJson
                                        {
                                            Index = 0,
                                            Rotate = 0,
                                            X = 0,
                                            Y = 0,
                                            Data = ["14_10_StartNodeSorc", "10_10_Generic_Socket"],
                                            Glyph = new Dictionary<string, string> { ["10_10_Generic_Socket"] = "ParagonGlyph_003" },
                                            GlyphRank = new Dictionary<string, int> { ["10_10_Generic_Socket"] = 100 }
                                        },
                                        ["Paragon_Sorc_03"] = new D2CoreBuildDataVariantParagonJson
                                        {
                                            Index = 1,
                                            Rotate = 3,
                                            X = 0,
                                            Y = -1,
                                            Data = ["10_0_Generic_Gate", "10_1_Generic_Normal_Int"]
                                        }
                                    }
                                }
                            ]
                        }
                    }
                ]
            };

            var dispatcher = new WebRpcDispatcher(NullLogger<WebRpcDispatcher>.Instance);
            new PresetsRpcHandler(affixManager, settingsManager, snapshotService).RegisterAll(dispatcher);
            new BuildsRpcHandler(affixManager, settingsManager, buildsManager, snapshotService).RegisterAll(dispatcher);
            new SnapshotRpcHandler(snapshotService, affixManager, settingsManager).RegisterAll(dispatcher);

            // 1. presets.list & presets.activate
            string listRaw = await dispatcher.DispatchJsonAsync("""{"id":1,"method":"presets.list"}""");
            using (var doc = JsonDocument.Parse(listRaw))
            {
                Assert.That(doc.RootElement.GetProperty("result").GetProperty("presets").GetArrayLength(), Is.EqualTo(2));
            }

            string actRaw = await dispatcher.DispatchJsonAsync("""{"id":2,"method":"presets.activate","params":{"name":"TestBuild - V2"}}""");
            using (var doc = JsonDocument.Parse(actRaw))
            {
                Assert.That(doc.RootElement.GetProperty("result").GetProperty("activePresetName").GetString(), Is.EqualTo("TestBuild - V2"));
            }

            // 2. builds.getStudioContext
            string ctxRaw = await dispatcher.DispatchJsonAsync("""{"id":3,"method":"builds.getStudioContext","params":{"presetName":"TestBuild - V1","variantName":"V1"}}""");
            using (var doc = JsonDocument.Parse(ctxRaw))
            {
                var res = doc.RootElement.GetProperty("result");
                Assert.That(res.GetProperty("buildId").GetString(), Is.EqualTo("B1"));
                Assert.That(res.GetProperty("classKey").GetString(), Is.EqualTo("Sorcerer"));
                Assert.That(res.GetProperty("activeSlotCount").GetInt32(), Is.EqualTo(1));
                Assert.That(res.GetProperty("slots").GetArrayLength(), Is.EqualTo(1));
                Assert.That(res.GetProperty("slots").EnumerateArray().Any(s => s.GetProperty("slotKey").GetString() == "ranged"), Is.False);
                var helmSlot = res.GetProperty("slots")[0];
                Assert.That(helmSlot.GetProperty("quality").GetInt32(), Is.EqualTo(25));
                Assert.That(helmSlot.GetProperty("baseStatText").GetString(), Does.Contain("护甲"));
                Assert.That(helmSlot.GetProperty("sockets")[0].GetProperty("iconUrl").GetString(), Does.Contain("/gem/"));
                Assert.That(helmSlot.GetProperty("sockets")[0].GetProperty("effect").GetString(), Is.EqualTo("+150 点智力"));
                Assert.That(res.GetProperty("paragon").GetProperty("boards").GetArrayLength(), Is.EqualTo(2));
                Assert.That(res.GetProperty("paragon").GetProperty("boards")[1].GetProperty("rotate").GetInt32(), Is.EqualTo(3));
                Assert.That(res.GetProperty("paragon").GetProperty("boards")[1].GetProperty("worldY").GetInt32(), Is.EqualTo(-1));
                Assert.That(res.GetProperty("guide").GetProperty("sections").GetArrayLength(), Is.EqualTo(1));
            }

            settingsManager.Settings.SelectedAppLanguage = "zh-CN";
            settingsManager.Settings.SelectedAffixLanguage = "enUS";
            affixManager.AffixPresets.Add(new AffixPreset
            {
                Name = "foreign", SourceSite = "D4Builds", SourceBuildId = "other",
                ImportedEquipment = new()
                {
                    ["helm"] = new ImportedGear
                    {
                        Id = "Unknown;Helm_Unique_Generic_003", OriginalName = "Godslayer Crown", Unique = true,
                        Modifiers =
                        [
                            new ImportedModifier("S04_Life", "Maximum Life", true, false) { Value = "1450" },
                            new ImportedModifier("CoreStat_Intelligence", "Intelligence", false, false),
                            new ImportedModifier("", "Aspect Of Shredding Blades", false, false),
                            new ImportedModifier("UnknownId", "Unknown modifier", false, false),
                            new ImportedModifier("Unknown;S04_Life", "Maximum Life", false, true)
                        ]
                    }
                }
            });
            using (var foreign = JsonDocument.Parse(await dispatcher.DispatchJsonAsync(
                """{"id":11,"method":"builds.getStudioContext","params":{"presetName":"foreign"}}""")))
            {
                var slot = foreign.RootElement.GetProperty("result").GetProperty("slots").EnumerateArray().Single();
                Assert.That(slot.GetProperty("itemName").GetString(), Is.EqualTo("弑神者之冠"));
                Assert.That(slot.GetProperty("iconUrl").GetString(), Does.Contain("/Helm_Unique_Generic_003").And.Not.Contain("Talisman"));
                Assert.That(slot.GetProperty("affixes").EnumerateArray().Select(a => a.GetProperty("label").GetString()),
                    Is.EqualTo(new[] { "生命上限", "智力", "碎切刀锋之威能", "Unknown modifier", "生命上限" }));
                Assert.That(slot.GetProperty("aspectDescription").GetString(), Does.Not.Contain("#"));
                var rows = slot.GetProperty("affixes");
                Assert.That(rows[0].GetProperty("value").GetString(), Is.EqualTo("1450"));
                Assert.That(rows[1].TryGetProperty("value", out _), Is.False);
                Assert.That(rows[0].GetProperty("greater").GetBoolean(), Is.True);
                Assert.That(rows[4].GetProperty("tempered").GetBoolean(), Is.True);
            }

            var imported = affixManager.AffixPresets.Single(p => p.Name == "foreign").ImportedEquipment!;
            imported.Clear();
            const string context = """{"id":12,"method":"builds.getStudioContext","params":{"presetName":"foreign"}}""";
            using (var empty = JsonDocument.Parse(await dispatcher.DispatchJsonAsync(context)))
            {
                Assert.That(empty.RootElement.GetProperty("result").GetProperty("activeSlotCount").GetInt32(), Is.Zero);
                Assert.That(empty.RootElement.GetProperty("result").GetProperty("slots").GetArrayLength(), Is.Zero);
            }
            imported["ring1"] = new ImportedGear { Id = "unknown1", OriginalName = "Unknown Ring" };
            imported["ring2"] = new ImportedGear { Id = "unknown2", OriginalName = "Unknown Ring",
                Modifiers = [new ImportedModifier("", "Unknown temper", false, true)] };
            using (var rings = JsonDocument.Parse(await dispatcher.DispatchJsonAsync(context)))
            {
                var slots = rings.RootElement.GetProperty("result").GetProperty("slots").EnumerateArray()
                    .ToDictionary(x => x.GetProperty("slotKey").GetString()!);
                Assert.That(slots["ring1"].GetProperty("affixes").GetArrayLength(), Is.Zero);
                Assert.That(slots["ring2"].GetProperty("itemName").GetString(), Is.EqualTo("Unknown Ring"));
                Assert.That(slots["ring2"].GetProperty("affixes")[0].GetProperty("tempered").GetBoolean(), Is.True);
            }

            // 3. builds.saveWarPlanProgress
            string saveWpRaw = await dispatcher.DispatchJsonAsync("""{"id":4,"method":"builds.saveWarPlanProgress","params":{"treeKey":"Warplans_Pit","history":[729,730]}}""");
            using (var doc = JsonDocument.Parse(saveWpRaw))
            {
                Assert.That(doc.RootElement.GetProperty("result").GetProperty("ok").GetBoolean(), Is.True);
                Assert.That(doc.RootElement.GetProperty("result").GetProperty("count").GetInt32(), Is.EqualTo(2));
            }

            // 4. snapshot.* CRUD & diagnostics
            string toggleCapRaw = await dispatcher.DispatchJsonAsync("""{"id":5,"method":"snapshot.toggleCapture","params":{"enabled":true}}""");
            using (var doc = JsonDocument.Parse(toggleCapRaw))
            {
                Assert.That(doc.RootElement.GetProperty("result").GetProperty("isCapturing").GetBoolean(), Is.True);
            }

            string lockRaw = await dispatcher.DispatchJsonAsync("""{"id":6,"method":"snapshot.toggleLock","params":{"slotKey":"helm"}}""");
            using (var doc = JsonDocument.Parse(lockRaw))
            {
                var helm = doc.RootElement.GetProperty("result").GetProperty("report").GetProperty("slots")
                    .EnumerateArray().First(s => s.GetProperty("slotKey").GetString() == "helm");
                Assert.That(helm.GetProperty("equippedItem").GetProperty("isLocked").GetBoolean(), Is.True);
            }

            string updateAffixRaw = await dispatcher.DispatchJsonAsync("""{"id":7,"method":"snapshot.updateAffixValue","params":{"slotKey":"helm","affixIndex":0,"newValue":155}}""");
            using (var doc = JsonDocument.Parse(updateAffixRaw))
            {
                var helm = doc.RootElement.GetProperty("result").GetProperty("report").GetProperty("slots")
                    .EnumerateArray().First(s => s.GetProperty("slotKey").GetString() == "helm");
                Assert.That(helm.GetProperty("equippedItem").GetProperty("affixes")[0].GetProperty("value").GetDouble(), Is.EqualTo(155));
            }

            string createProfRaw = await dispatcher.DispatchJsonAsync("""{"id":8,"method":"snapshot.createProfile","params":{"name":"P2"}}""");
            using (var doc = JsonDocument.Parse(createProfRaw))
            {
                Assert.That(doc.RootElement.GetProperty("result").GetProperty("activeProfile").GetString(), Is.EqualTo("P2"));
            }
        }
        finally
        {
            try { Directory.Delete(tempDir, true); } catch { }
        }
    }

    private sealed class FakeBuildsManagerD4Builds : IBuildsManagerD4Builds
    {
        public List<D4BuildsBuild> D4BuildsBuilds { get; set; } = [];
        public void CreatePresetFromD4BuildsBuild(D4BuildsBuildVariant d4BuildsBuild, string buildNameOriginal, string buildName) { }
        public void ImportPageBuild(D4BuildsBuild build, Func<object, bool>? acceptUpdate = null) => throw new NotSupportedException();
        public void DownloadD4BuildsBuild(string buildIdD4Builds) { }
        public void RemoveD4BuildsBuild(string buildId) => D4BuildsBuilds.RemoveAll(b => b.Id == buildId);
    }

    private sealed class FakeBuildsManagerInfinityBuilds : IBuildsManagerInfinityBuilds
    {
        public List<InfinityBuildsBuild> InfinityBuildsBuilds { get; set; } = [];
        public void CreatePresetFromInfinityBuildsBuild(InfinityBuildsBuildVariant infinityBuildsBuild, string buildNameOriginal, string buildName) { }
        public void ImportPageBuild(string url, string json, Func<object, bool>? acceptUpdate = null) => throw new NotSupportedException();
        public void DownloadInfinityBuildsBuild(string buildUrlInfinityBuilds) { }
        public void RemoveInfinityBuildsBuild(string buildId) => InfinityBuildsBuilds.RemoveAll(b => b.Id == buildId);
    }

    private sealed class FakeBuildsManagerMaxroll : IBuildsManagerMaxroll
    {
        public List<MaxrollBuild> MaxrollBuilds { get; set; } = [];
        public AffixPreset BuildProfilePreset(MaxrollBuild build, string profile, string name) => new() { Name = name };
        public void CreatePresetFromMaxrollBuild(MaxrollBuild maxrollBuild, string profile, string name) { }
        public Task ImportPlannerAsync(string id, Func<object, bool>? acceptUpdate = null) => throw new NotSupportedException();
        public void DownloadMaxrollBuild(string name) { }
        public void RemoveMaxrollBuild(string buildId) => MaxrollBuilds.RemoveAll(b => b.Id == buildId);
    }

    private sealed class FakeBuildsManagerMobalytics : IBuildsManagerMobalytics
    {
        public List<MobalyticsBuild> MobalyticsBuilds { get; set; } = [];
        public List<MobalyticsProfile> MobalyticsProfiles { get; set; } = [];
        public void CreatePresetFromMobalyticsBuild(MobalyticsBuildVariant mobalyticsBuild, string buildNameOriginal, string buildName) { }
        public void ImportPageBuild(string url, string json, Func<object, bool>? acceptUpdate = null) => throw new NotSupportedException();
        public void DownloadMobalyticsBuild(string buildUrl) { }
        public void RemoveMobalyticsBuild(string buildId) => MobalyticsBuilds.RemoveAll(b => b.Id == buildId);
        public void RemoveMobalyticsProfile(string profileIdName) { }
    }

    private static Dictionary<string, byte[]?> SnapshotConfigFiles()
    {
        string[] paths =
        [
            Path.Combine("Config", "AffixPresets-v2.json"),
            Path.Combine("Config", "MinimalAffixValues.json"),
            Path.Combine("Config", "LootChecklistProgress.json"),
            Path.Combine("Config", "DungeonTiers.json")
        ];
        var backup = new Dictionary<string, byte[]?>(StringComparer.OrdinalIgnoreCase);
        foreach (string p in paths)
        {
            backup[p] = File.Exists(p) ? File.ReadAllBytes(p) : null;
        }
        return backup;
    }

    private static void RestoreConfigFiles(Dictionary<string, byte[]?> backup)
    {
        foreach (var (p, bytes) in backup)
        {
            try
            {
                if (bytes != null)
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(p)!);
                    File.WriteAllBytes(p, bytes);
                }
                else if (File.Exists(p))
                {
                    File.Delete(p);
                }
            }
            catch { }
        }
    }

    [Test]
    public async Task CommunityRefreshUpdatesTrackedStagesAndKeepsLocalEdits()
    {
        var backup = SnapshotConfigFiles();
        string tempDir = Directory.CreateTempSubdirectory("d4c-community-refresh").FullName;
        try
        {
            var settings = new SettingsManager { Settings = new SettingsD4 { SelectedAffixPreset = "My build", IsPickupFilterPaused = true } };
            var manager = new AffixManager(NullLogger<AffixManager>.Instance, settings);
            manager.AffixPresets.Clear();
            static D4BuildsBuild Draft(string name, string rule) => new()
            {
                Id = "example",
                Name = "Community build",
                Variants = [new() { Name = name, AffixPreset = new() { ItemAspects = [new() { Id = rule }] } }]
            };
            var old = Draft("Endgame", "old-aspect");
            var changed = Draft("Endgame", "new-aspect");
            var unmatched = Draft("New name with different content", "different-aspect");
            var d4 = new FakeBuildsManagerD4Builds { D4BuildsBuilds = [old] };
            var first = new AffixPreset
            {
                Name = "My build", SourceSite = "D4Builds", SourceBuildId = old.Id, SourceVariantName = "Endgame",
                ItemAffixes = [new() { Id = "my-rule" }], ItemAspects = [new() { Id = "old-aspect" }],
                CompletedEquipmentSlots = ["helm"], IsFavoriteStage = true,
            };
            var other = new AffixPreset
            {
                Name = "Other copy", SourceSite = "D4Builds", SourceBuildId = old.Id, SourceVariantName = "Endgame",
                ItemAspects = [new() { Id = "other-rule" }]
            };
            manager.AffixPresets.AddRange([first, other]);

            using var snapshot = new CharacterSnapshotService(manager, Path.Combine(tempDir, "snapshot.json"));
            int reads = 0;
            var candidate = changed;
            var hub = new BuildsHubRpcHandler(manager, settings, snapshot, new FakeBuildsManagerD2Core(), d4,
                new FakeBuildsManagerInfinityBuilds(), new FakeBuildsManagerMaxroll(), new FakeBuildsManagerMobalytics(),
                refreshPage: (_, accept) =>
                {
                    reads++;
                    if (accept(candidate)) d4.D4BuildsBuilds[0] = candidate;
                    return Task.CompletedTask;
                });

            await hub.RefreshImportedBuildsAsync(CancellationToken.None);
            Assert.That(reads, Is.EqualTo(1), "Both copies use the same community plan");
            var updated = manager.AffixPresets.Single(p => p.Name == "My build");
            Assert.That(updated.ItemAffixes.Single().Id, Is.EqualTo("my-rule"));
            Assert.That(updated.ItemAspects.Single().Id, Is.EqualTo("new-aspect"));
            Assert.That(updated.IsFavoriteStage, Is.True);
            Assert.That(updated.CompletedEquipmentSlots, Is.EqualTo(new[] { "helm" }));
            Assert.That(manager.AffixPresets.Single(p => p.Name == "Other copy").ItemAspects.Single().Id, Is.EqualTo("other-rule"));
            Assert.That(settings.Settings.SelectedAffixPreset, Is.EqualTo("My build"));
            Assert.That(settings.Settings.IsPickupFilterPaused, Is.True);

            candidate = unmatched;
            await hub.RefreshImportedBuildsAsync(CancellationToken.None);
            Assert.That(reads, Is.EqualTo(2));
            Assert.That(d4.D4BuildsBuilds.Single(), Is.SameAs(changed));
            Assert.That(manager.AffixPresets.Single(p => p.Name == "My build").SourceStageId, Is.EqualTo(updated.SourceStageId));
        }
        finally
        {
            RestoreConfigFiles(backup);
            Directory.Delete(tempDir, true);
        }
    }

    [Test]
    public async Task DownloadAndStartImportsEveryStageAndRemembersTheSelectedStage()
    {
        var backup = SnapshotConfigFiles();
        string tempDir = Directory.CreateTempSubdirectory("d4c-community-import").FullName;
        try
        {
            var settings = new SettingsManager { Settings = new SettingsD4 { IsPickupFilterPaused = true } };
            var manager = new AffixManager(NullLogger<AffixManager>.Instance, settings);
            manager.AffixPresets.Clear();
            using var snapshot = new CharacterSnapshotService(manager, Path.Combine(tempDir, "snapshot.json"));
            var maxroll = new FakeBuildsManagerMaxroll();
            int launches = 0;
            var hub = new BuildsHubRpcHandler(manager, settings, snapshot, new FakeBuildsManagerD2Core(), new FakeBuildsManagerD4Builds(),
                new FakeBuildsManagerInfinityBuilds(), maxroll, new FakeBuildsManagerMobalytics(),
                importPage: target =>
                {
                    maxroll.MaxrollBuilds = [new() { Id = target.DisplayId, Name = "My source", Data = new()
                        { Profiles = [new() { Name = "First" }, new() { Name = "Second" }] } }];
                    return Task.CompletedTask;
                },
                enablePickupCapture: () => launches++);
            var rpc = new WebRpcDispatcher(NullLogger<WebRpcDispatcher>.Instance);
            hub.RegisterAll(rpc);
            async Task<JsonElement> Call(string method, object args)
            {
                var reply = JsonSerializer.Deserialize<JsonElement>(await rpc.DispatchJsonAsync(
                    JsonSerializer.Serialize(new { id = 1, method, @params = args })));
                Assert.That(reply.TryGetProperty("result", out var result), Is.True, reply.ToString());
                return result;
            }

            const string url = "https://maxroll.gg/d4/planner/abc12345";
            var first = await Call("builds.downloadByUrl", new { url, activateOnImport = true });
            Assert.That(manager.AffixPresets, Has.Count.EqualTo(2));
            Assert.That(first.GetProperty("activePresetName").GetString(), Is.EqualTo(settings.Settings.SelectedAffixPreset));
            Assert.That(manager.AffixPresets[0].SourceVariantName, Is.EqualTo("First"));
            Assert.That(settings.Settings.IsPickupFilterPaused, Is.False);
            Assert.That(launches, Is.EqualTo(1));

            var second = manager.AffixPresets.Single(preset => preset.SourceVariantName == "Second");
            await Call("builds.importStages", new
            {
                source = "Maxroll", buildId = "abc12345", stageIds = new[] { second.SourceStageId }, startStageId = second.SourceStageId
            });
            await Call("builds.downloadByUrl", new { url, activateOnImport = true });
            Assert.That(settings.Settings.SelectedAffixPreset, Is.EqualTo(second.Name));
            Assert.That(manager.AffixPresets, Has.Count.EqualTo(2));
            Assert.That(launches, Is.EqualTo(3));
        }
        finally
        {
            RestoreConfigFiles(backup);
            Directory.Delete(tempDir, true);
        }
    }

    [Test]
    public async Task ImportedStagesReuseOnePresetAndKeepEditsSeparate()
    {
        var backup = SnapshotConfigFiles();
        string tempDir = Directory.CreateTempSubdirectory("d4c-stages").FullName;
        try
        {
            var settings = new SettingsManager { Settings = new SettingsD4 { SelectedAppLanguage = "zh-CN" } };
            var manager = new AffixManager(NullLogger<AffixManager>.Instance, settings);
            manager.AffixPresets.Clear();
            var manual = new AffixPreset { Name = "Test" };
            manager.AffixPresets.Add(manual);
            using var snapshot = new CharacterSnapshotService(manager, Path.Combine(tempDir, "snapshot.json"));
            var d2 = new FakeBuildsManagerD2Core();
            var infinity = new FakeBuildsManagerInfinityBuilds();
            var template = new AffixPreset { ImportedEquipment = new() { ["ring2"] = new ImportedGear { OriginalName = "Ring" } } };
            infinity.InfinityBuildsBuilds.Add(new InfinityBuildsBuild
            {
                Name = "Test", Id = "same", Url = "https://infinitybuilds.gg/en/builds/same",
                Variants = [new() { Name = "End", AffixPreset = template },
                            new() { Name = "Push", AffixPreset = new() { ImportedEquipment = new() } }]
            });
            var maxroll = new FakeBuildsManagerMaxroll();
            maxroll.MaxrollBuilds.Add(new MaxrollBuild { Id = "same", Name = "Test", Data = new() { Profiles = [new() { Name = "End" }] } });
            var hub = new BuildsHubRpcHandler(manager, settings, snapshot, d2, new FakeBuildsManagerD4Builds(),
                infinity, maxroll, new FakeBuildsManagerMobalytics(), remoteDataSyncService: null);
            var rpc = new WebRpcDispatcher(NullLogger<WebRpcDispatcher>.Instance);
            hub.RegisterAll(rpc);
            new BuildsRpcHandler(manager, settings, d2, snapshot, hub).RegisterAll(rpc);
            async Task<JsonElement> Call(string method, object args)
            {
                var raw = await rpc.DispatchJsonAsync(JsonSerializer.Serialize(new { id = 1, method, @params = args }));
                return JsonSerializer.Deserialize<JsonElement>(raw);
            }
            const string create = "builds.createPresetFromLocalBuild";
            const string change = "builds.switchVariant";
            var request = new { source = "InfinityBuilds", buildId = "same", variantName = "End" };
            string name = (await Call(create, request)).GetProperty("result").GetProperty("presetName").GetString()!;
            Assert.That(name, Is.EqualTo("Test (2)"));
            AffixPreset Current() => manager.AffixPresets.Single(p => p.Name == name);
            var checklist = Current().LootChecklistId;
            Current().PinnedFarmingTargets = ["keep"];
            Current().BuildNotes = "notes";
            Current().ItemSigils.Add(new ItemAffix { Id = "edited" });
            Assert.That(template.ItemSigils, Is.Empty);

            var push = (await Call(change, new { presetName = name, buildId = "same", variantName = "Push" })).GetProperty("result");
            Assert.That(push.GetProperty("variants").GetArrayLength(), Is.EqualTo(2));
            Assert.That(push.GetProperty("slots").GetArrayLength(), Is.Zero);
            Assert.That(Current().ItemSigils, Is.Empty);
            Assert.That(Current().LootChecklistId, Is.EqualTo(checklist));
            Assert.That(Current().PinnedFarmingTargets, Does.Contain("keep"));
            Assert.That(Current().BuildNotes, Is.EqualTo("notes"));
            Assert.That((await Call(change, new { presetName = name, variantName = "missing" })).TryGetProperty("error", out _), Is.True);
            Assert.That(Current().SourceVariantName, Is.EqualTo("Push"));
            var end = (await Call(change, new { presetName = name, variantName = "End" })).GetProperty("result");
            Assert.That(end.GetProperty("slots")[0].GetProperty("slotKey").GetString(), Is.EqualTo("ring2"));
            Assert.That(Current().ItemSigils.Single().Id, Is.EqualTo("edited"));
            Assert.That((await Call(create, request)).GetProperty("result").GetProperty("presetName").GetString(), Is.EqualTo(name));
            Assert.That(Current().ItemSigils, Is.Empty);
            Assert.That(manager.AffixPresets.Count, Is.EqualTo(2));
            await Call(create, new { source = "Maxroll", buildId = "same", variantName = "End" });
            Assert.That(manager.AffixPresets.Count, Is.EqualTo(3));
            Assert.That(manager.AffixPresets, Does.Contain(manual));
            Assert.That(Current().SourceSite, Is.EqualTo("InfinityBuilds"));
        }
        finally
        {
            RestoreConfigFiles(backup);
            Directory.Delete(tempDir, true);
        }
    }

    [Test]
    public async Task Phase2PresetsShareCodeAndHubHandlersWorkEndToEnd()
    {
        var backup = SnapshotConfigFiles();
        string tempDir = Path.Combine(Path.GetTempPath(), $"d4c-phase2-hub-{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);
        try
        {
            await File.WriteAllTextAsync(Path.Combine(tempDir, "CuratedBuilds.json"), """
            {
              "version": "s16-test",
              "builds": [
                {
                  "id": "sorc-test-curated",
                  "classId": "sorc",
                  "tier": "S+",
                  "nameZh": "电矛测试构筑",
                  "nameEn": "Spear Test",
                  "playstyleTags": ["速刷"],
                  "summaryZh": "测试简介",
                  "summaryEn": "Test summary",
                  "sourceSite": "D2Core",
                  "browseUrl": "https://www.d2core.com/d4/builds",
                  "coreUniques": [],
                  "coreAspects": []
                }
              ]
            }
            """);

            var settingsManager = new SettingsManager
            {
                Settings = new SettingsD4
                {
                    SelectedAppLanguage = "zh-CN",
                    SelectedAffixLanguage = "zhCN",
                    SelectedAffixPreset = "Starter Preset"
                }
            };
            IAffixManager affixManager = new AffixManager(NullLogger<AffixManager>.Instance, settingsManager);
            affixManager.AffixPresets.Clear();
            affixManager.AffixPresets.Add(new AffixPreset
            {
                Name = "Starter Preset",
                LootChecklistId = Guid.NewGuid(),
                ItemAffixes = [new ItemAffix { Id = "CoreStat_Intelligence", Type = "helm", IsGreater = true }]
            });

            using var snapshotService = new CharacterSnapshotService(affixManager, Path.Combine(tempDir, "Snapshot.json"));
            var d2CoreMgr = new FakeBuildsManagerD2Core
            {
                D2CoreBuilds =
                [
                    new D2CoreBuild
                    {
                        Id = "9aBc",
                        Name = "D2C 测试BD",
                        Date = "2026-12-15",
                        Data = new D2CoreBuildDataJson
                        {
                            Id = "9aBc",
                            Variants = [new D2CoreBuildDataVariantJson { Name = "冲层版" }]
                        }
                    }
                ]
            };

            string? openedBrowserUrl = null;
            var dispatcher = new WebRpcDispatcher(NullLogger<WebRpcDispatcher>.Instance);
            new PresetsRpcHandler(affixManager, settingsManager, snapshotService).RegisterAll(dispatcher);
            var importCompletion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            new BuildsHubRpcHandler(
                affixManager,
                settingsManager,
                snapshotService,
                d2CoreMgr,
                new FakeBuildsManagerD4Builds(),
                new FakeBuildsManagerInfinityBuilds(),
                new FakeBuildsManagerMaxroll(),
                new FakeBuildsManagerMobalytics(),
                remoteDataSyncService: null,
                openBrowserCallback: url => openedBrowserUrl = url,
                dataDirectory: tempDir,
                importPage: _ => importCompletion.Task).RegisterAll(dispatcher);

            var download = dispatcher.DispatchJsonAsync("""{"id":12,"method":"builds.downloadByUrl","params":{"url":"25I3"}}""");
            Assert.That(download.IsCompleted, Is.False);
            importCompletion.SetResult();
            using (var imported = JsonDocument.Parse(await download))
                Assert.That(imported.RootElement.GetProperty("result").GetProperty("imported").GetBoolean(), Is.True);

            // 1. presets.create (with copyFrom)
            string createRaw = await dispatcher.DispatchJsonAsync("""{"id":1,"method":"presets.create","params":{"name":"Clone Preset","copyFrom":"Starter Preset"}}""");
            using (var doc = JsonDocument.Parse(createRaw))
            {
                Assert.That(doc.RootElement.GetProperty("result").GetProperty("presetName").GetString(), Is.EqualTo("Clone Preset"));
                Assert.That(doc.RootElement.GetProperty("result").GetProperty("list").GetProperty("presets").GetArrayLength(), Is.EqualTo(2));
            }

            // 2. presets.exportCode & presets.importCode
            string exportRaw = await dispatcher.DispatchJsonAsync("""{"id":2,"method":"presets.exportCode","params":{"name":"Clone Preset"}}""");
            string shareCode;
            using (var doc = JsonDocument.Parse(exportRaw))
            {
                shareCode = doc.RootElement.GetProperty("result").GetProperty("code").GetString() ?? "";
                Assert.That(shareCode, Does.StartWith("D4C1:"));
            }

            string importPayload = JsonSerializer.Serialize(new
            {
                id = 3,
                method = "presets.importCode",
                @params = new { code = shareCode, customName = "Imported From Code", activate = true }
            });
            string importRaw = await dispatcher.DispatchJsonAsync(importPayload);
            using (var doc = JsonDocument.Parse(importRaw))
            {
                var res = doc.RootElement.GetProperty("result");
                Assert.That(res.GetProperty("presetName").GetString(), Is.EqualTo("Imported From Code"));
                Assert.That(res.GetProperty("affixCount").GetInt32(), Is.EqualTo(1));
            }

            // 3. presets.rename & presets.delete
            string renameRaw = await dispatcher.DispatchJsonAsync("""{"id":4,"method":"presets.rename","params":{"oldName":"Imported From Code","newName":"Renamed Code"}}""");
            using (var doc = JsonDocument.Parse(renameRaw))
            {
                Assert.That(doc.RootElement.GetProperty("result").GetProperty("newName").GetString(), Is.EqualTo("Renamed Code"));
                Assert.That(settingsManager.Settings.SelectedAffixPreset, Is.EqualTo("Renamed Code"));
            }

            string deleteRaw = await dispatcher.DispatchJsonAsync("""{"id":5,"method":"presets.delete","params":{"name":"Renamed Code"}}""");
            using (var doc = JsonDocument.Parse(deleteRaw))
            {
                Assert.That(doc.RootElement.GetProperty("result").GetProperty("deleted").GetBoolean(), Is.True);
            }

            // 4. builds.getHubData & builds.importCurated
            string hubRaw = await dispatcher.DispatchJsonAsync("""{"id":6,"method":"builds.getHubData"}""");
            using (var doc = JsonDocument.Parse(hubRaw))
            {
                var res = doc.RootElement.GetProperty("result");
                Assert.That(res.GetProperty("curatedBuilds").GetArrayLength(), Is.Zero);
                Assert.That(res.GetProperty("portals").GetArrayLength(), Is.EqualTo(5));
                Assert.That(res.GetProperty("localBuilds").GetArrayLength(), Is.EqualTo(1));
            }

            string importCuratedRaw = await dispatcher.DispatchJsonAsync("""{"id":7,"method":"builds.importCurated","params":{"buildId":"sorc-test-curated"}}""");
            using (var doc = JsonDocument.Parse(importCuratedRaw))
            {
                Assert.That(doc.RootElement.GetProperty("result").GetProperty("presetName").GetString(), Is.EqualTo("电矛测试构筑"));
            }

            // 5. builds.detectUrl, builds.createPresetFromLocalBuild, builds.openCommunityBrowser
            string detectRaw = await dispatcher.DispatchJsonAsync("""{"id":8,"method":"builds.detectUrl","params":{"url":"https://www.d2core.com/d4/planner?bd=1X9z"}}""");
            using (var doc = JsonDocument.Parse(detectRaw))
            {
                var res = doc.RootElement.GetProperty("result");
                Assert.That(res.GetProperty("detected").GetBoolean(), Is.True);
                Assert.That(res.GetProperty("source").GetString(), Is.EqualTo("D2Core"));
                Assert.That(res.GetProperty("displayId").GetString(), Is.EqualTo("1X9z"));
            }

            string shorthandRaw = await dispatcher.DispatchJsonAsync("""{"id":9,"method":"builds.detectUrl","params":{"url":"25I3"}}""");
            using (var doc = JsonDocument.Parse(shorthandRaw))
            {
                var res = doc.RootElement.GetProperty("result");
                Assert.That(res.GetProperty("detected").GetBoolean(), Is.True);
                Assert.That(res.GetProperty("importTarget").GetString(), Is.EqualTo("25I3"));
            }

            string localPresetRaw = await dispatcher.DispatchJsonAsync("""{"id":10,"method":"builds.createPresetFromLocalBuild","params":{"source":"D2Core","buildId":"9aBc","variantName":"冲层版"}}""");
            using (var doc = JsonDocument.Parse(localPresetRaw))
            {
                Assert.That(doc.RootElement.GetProperty("result").GetProperty("presetName").GetString(), Is.EqualTo("D2C 测试BD - 冲层版"));
                Assert.That(d2CoreMgr.CreatePresetCalled, Is.True);
            }

            string openBrowserRaw = await dispatcher.DispatchJsonAsync("""{"id":11,"method":"builds.openCommunityBrowser","params":{"url":"https://www.d2core.com/d4/builds"}}""");
            using (var doc = JsonDocument.Parse(openBrowserRaw))
            {
                Assert.That(doc.RootElement.GetProperty("result").GetProperty("opened").GetBoolean(), Is.True);
                Assert.That(openedBrowserUrl, Is.EqualTo("https://www.d2core.com/d4/builds"));
            }
        }
        finally
        {
            try { Directory.Delete(tempDir, true); } catch { }
            RestoreConfigFiles(backup);
        }
    }

    [Test]
    public async Task Phase2AffixesWorkbenchAndEnchantPoolHandlersWorkEndToEnd()
    {
        var backup = SnapshotConfigFiles();
        try
        {
            var settingsManager = new SettingsManager
            {
                Settings = new SettingsD4
                {
                    SelectedAppLanguage = "zh-CN",
                    SelectedAffixLanguage = "zhCN",
                    SelectedAffixPreset = "Workbench Test"
                }
            };
            IAffixManager affixManager = new AffixManager(NullLogger<AffixManager>.Instance, settingsManager);
            affixManager.AffixPresets.Clear();
            affixManager.AffixPresets.Add(new AffixPreset
            {
                Name = "Workbench Test",
                LootChecklistId = Guid.NewGuid()
            });

            string sampleAffixId = affixManager.Affixes.First(a => !string.IsNullOrWhiteSpace(a.Description)).IdName;
            string sampleAspectId = affixManager.Aspects.First(a => !string.IsNullOrWhiteSpace(a.Name)).IdName;
            string sampleUniqueId = affixManager.Uniques.First(u => !string.IsNullOrWhiteSpace(u.Name)).IdName;
            string sampleSigilId = affixManager.Sigils.First(s => !string.IsNullOrWhiteSpace(s.Name)).IdName;
            string sampleRuneId = affixManager.Runes.First(r => !string.IsNullOrWhiteSpace(r.Name)).IdName;

            var dispatcher = new WebRpcDispatcher(NullLogger<WebRpcDispatcher>.Instance);
            new AffixesRpcHandler(affixManager, settingsManager).RegisterAll(dispatcher);

            // 1. affixes.getCatalog
            string catRaw = await dispatcher.DispatchJsonAsync("""{"id":1,"method":"affixes.getCatalog"}""");
            using (var doc = JsonDocument.Parse(catRaw))
            {
                var res = doc.RootElement.GetProperty("result");
                Assert.That(res.GetProperty("slots").GetArrayLength(), Is.EqualTo(12));
                Assert.That(res.GetProperty("slots").EnumerateArray().Any(s => s.GetProperty("key").GetString() == "charm"), Is.True);
                Assert.That(res.GetProperty("classes").GetArrayLength(), Is.EqualTo(8));
                Assert.That(res.GetProperty("affixes").GetArrayLength(), Is.GreaterThan(100));
                Assert.That(res.GetProperty("aspects").GetArrayLength(), Is.GreaterThan(50));
                Assert.That(res.GetProperty("uniques").GetArrayLength(), Is.GreaterThan(50));
                Assert.That(res.GetProperty("sigils").GetArrayLength(), Is.GreaterThan(20));
                Assert.That(res.GetProperty("runes").GetArrayLength(), Is.GreaterThan(10));
            }

            // 2. Toggle affix / aspect / unique / sigil / rune and persist to Config/AffixPresets-v2.json
            string toggleAffix = JsonSerializer.Serialize(new
            {
                id = 2,
                method = "affixes.toggleSlotMatrix",
                @params = new { category = "affix", id = sampleAffixId, type = "helm", enabled = true, isGreater = true, colorKey = "gold" }
            });
            string toggleAffixRes = await dispatcher.DispatchJsonAsync(toggleAffix);
            using (var doc = JsonDocument.Parse(toggleAffixRes))
            {
                var affixes = doc.RootElement.GetProperty("result").GetProperty("affixes");
                Assert.That(affixes.GetArrayLength(), Is.EqualTo(1));
                Assert.That(affixes[0].GetProperty("colorKey").GetString(), Is.EqualTo("gold"));
                Assert.That(affixes[0].GetProperty("isGreater").GetBoolean(), Is.True);
            }

            await dispatcher.DispatchJsonAsync(JsonSerializer.Serialize(new
            {
                id = 3,
                method = "affixes.toggleSlotMatrix",
                @params = new { category = "aspect", id = sampleAspectId, type = "amulet", enabled = true }
            }));
            await dispatcher.DispatchJsonAsync(JsonSerializer.Serialize(new
            {
                id = 4,
                method = "affixes.toggleSlotMatrix",
                @params = new { category = "unique", id = sampleUniqueId, enabled = true }
            }));
            await dispatcher.DispatchJsonAsync(JsonSerializer.Serialize(new
            {
                id = 5,
                method = "affixes.toggleSlotMatrix",
                @params = new { category = "sigil", id = sampleSigilId, enabled = true }
            }));
            await dispatcher.DispatchJsonAsync(JsonSerializer.Serialize(new
            {
                id = 6,
                method = "affixes.toggleSlotMatrix",
                @params = new { category = "rune", id = sampleRuneId, enabled = true }
            }));

            // Verify JSON persistence on disk
            string persistedJson = await File.ReadAllTextAsync(Path.Combine("Config", "AffixPresets-v2.json"));
            Assert.That(persistedJson, Does.Contain(sampleAffixId));
            Assert.That(persistedJson, Does.Contain(sampleUniqueId));
            Assert.That(persistedJson, Does.Contain(sampleRuneId));

            // 3. Update rule color & remove rule
            string colorRes = await dispatcher.DispatchJsonAsync(JsonSerializer.Serialize(new
            {
                id = 7,
                method = "affixes.updateRuleColor",
                @params = new { category = "affix", id = sampleAffixId, type = "helm", colorKey = "cyan" }
            }));
            using (var doc = JsonDocument.Parse(colorRes))
            {
                Assert.That(doc.RootElement.GetProperty("result").GetProperty("affixes")[0].GetProperty("colorKey").GetString(), Is.EqualTo("cyan"));
            }

            string removeRes = await dispatcher.DispatchJsonAsync(JsonSerializer.Serialize(new
            {
                id = 8,
                method = "affixes.toggleSlotMatrix",
                @params = new { category = "affix", id = sampleAffixId, type = "helm", isGreater = true, enabled = false }
            }));
            using (var doc = JsonDocument.Parse(removeRes))
            {
                Assert.That(doc.RootElement.GetProperty("result").GetProperty("affixes").GetArrayLength(), Is.EqualTo(0));
            }

            // 4. Minimal value & Enchant pool query
            string minValRes = await dispatcher.DispatchJsonAsync(JsonSerializer.Serialize(new
            {
                id = 9,
                method = "affixes.setMinimalValue",
                @params = new { id = sampleAffixId, minimalValue = 125.5 }
            }));
            using (var doc = JsonDocument.Parse(minValRes))
            {
                Assert.That(doc.RootElement.GetProperty("result").GetProperty("minimalValue").GetDouble(), Is.EqualTo(125.5));
            }

            string poolRes = await dispatcher.DispatchJsonAsync("""{"id":10,"method":"affixes.getEnchantPool","params":{"slotKey":"ring","classIndex":0}}""");
            using (var doc = JsonDocument.Parse(poolRes))
            {
                var res = doc.RootElement.GetProperty("result");
                Assert.That(res.GetProperty("enchantableAffixes").GetArrayLength(), Is.GreaterThan(5));
                Assert.That(res.GetProperty("approximatePerRollChancePercent").GetDouble(), Is.GreaterThan(0));
            }
        }
        finally
        {
            RestoreConfigFiles(backup);
        }
    }

    private sealed class FakeSystemPresetManager : ISystemPresetManager
    {
        public List<SystemPreset> SystemPresets { get; } =
        [
            new SystemPreset { FileName = "1440p_SMF_zhCN.zip", Resolution = "2560x1440", Config = "SMF", Status = "Installed" }
        ];
        public List<string> ControllerConfig { get; } = [];
        public List<string> ControllerImages { get; } = [];
        public void AddController(string fileName) { }
        public void DownloadSystemPreset(string fileName) { }
        public void ExtractSystemPreset(string fileName) { }
        public bool IsControllerActive(string fileName) => false;
        public void LoadControllerImages() { }
        public void RemoveController(string fileName) { }
    }

    private sealed class FakeTradeItemManager : ITradeItemManager
    {
        public List<TradeItem> TradeItems { get; private set; } = [];
        public TradeItem? FindTradeItem(string itemType, List<Tuple<int, ItemAffix>> affixes, List<ItemAffixAreaDescriptor> affixAreas) => null;
        public void SaveTradeItems(List<TradeItem> tradeItems) => TradeItems = tradeItems.ToList();
    }

    [Test]
    public async Task Phase3SeasonSettingsTelemetryTradeAndToolsHandlersWorkEndToEnd()
    {
        var backup = SnapshotConfigFiles();
        string settingsPath = Path.Combine("Config", "Settings.json");
        byte[]? settingsBackup = File.Exists(settingsPath) ? File.ReadAllBytes(settingsPath) : null;

        string tempDir = Path.Combine(Path.GetTempPath(), $"d4c-phase3-{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);
        try
        {
            await File.WriteAllTextAsync(Path.Combine(tempDir, "SeasonGuide.json"), """
            {
              "version": "s16-test",
              "seasonNameZh": "S16 测试赛季",
              "seasonNameEn": "S16 Test",
              "milestones": [
                {
                  "id": "ms-1",
                  "stage": "leveling",
                  "category": "season",
                  "titleZh": "完成15级职业专精",
                  "titleEn": "Class Quest",
                  "summaryZh": "开启机制",
                  "summaryEn": "Unlock",
                  "roiTagZh": "高收益",
                  "roiTagEn": "High ROI",
                  "difficultyZh": "简单",
                  "difficultyEn": "Easy",
                  "earlyBonusScore": 100,
                  "difficultyPenalty": 5
                }
              ],
              "seasonSystems": [
                {
                  "id": "sys-1",
                  "titleZh": "赫拉迪姆封印",
                  "tagZh": "S16 核心",
                  "summaryZh": "插槽套装加成",
                  "priorityStepsZh": ["先激活套装"]
                }
              ],
              "buildSkillPlans": []
            }
            """);

            var settingsManager = new SettingsManager
            {
                Settings = new SettingsD4
                {
                    SelectedAppLanguage = "zh-CN",
                    SelectedAffixLanguage = "zhCN",
                    SelectedAffixPreset = "Phase3 Preset"
                }
            };
            IAffixManager affixManager = new AffixManager(NullLogger<AffixManager>.Instance, settingsManager);
            affixManager.AffixPresets.Clear();
            affixManager.AffixPresets.Add(new AffixPreset
            {
                Name = "Phase3 Preset",
                LootChecklistId = Guid.NewGuid(),
                ItemAffixes = [new ItemAffix { Id = "CoreStat_Intelligence", Type = "helm", IsGreater = true }]
            });

            using var snapshotService = new CharacterSnapshotService(affixManager, Path.Combine(tempDir, "Snapshot.json"));
            var seasonService = new SeasonGuideService(tempDir, Path.Combine(tempDir, "SeasonProgress.json"));
            using var farmingService = new FarmingTelemetryService(settingsManager, Path.Combine(tempDir, "FarmingSessions.json"));
            using var perfService = new PerformanceMonitorService(Path.Combine(tempDir, "perf.csv"));
            using var feedbackRecorder = new OcrFeedbackRecorder(settingsManager, Path.Combine(tempDir, "OcrFeedback"));
            var tradeManager = new FakeTradeItemManager();
            using var comparisonService = new ItemComparisonService();
            var bossPartyService = new BossPartyTrackerService(Path.Combine(tempDir, "BossParty.json"));
            var runewordAnalyzer = new RunewordCraftAnalyzer(Path.Combine(tempDir, "Runes.json"));

            bool topMostState = false;
            var dispatcher = new WebRpcDispatcher(NullLogger<WebRpcDispatcher>.Instance);
            new SeasonGuideRpcHandler(seasonService, affixManager, settingsManager, snapshotService, tempDir).RegisterAll(dispatcher);
            new SettingsRpcHandler(settingsManager, new FakeSystemPresetManager(), val => topMostState = val).RegisterAll(dispatcher);
            new TelemetryRpcHandler(farmingService, perfService, feedbackRecorder, settingsManager, _ => true).RegisterAll(dispatcher);
            new TradeRpcHandler(tradeManager, affixManager, settingsManager).RegisterAll(dispatcher);
            new ToolsRpcHandler(comparisonService, bossPartyService, runewordAnalyzer, affixManager, settingsManager).RegisterAll(dispatcher);

            // 1. season.*
            string seasonRaw = await dispatcher.DispatchJsonAsync("""{"id":1,"method":"season.getOverview"}""");
            using (var doc = JsonDocument.Parse(seasonRaw))
            {
                var res = doc.RootElement.GetProperty("result");
                Assert.That(res.GetProperty("seasonName").GetString(), Is.EqualTo("S16 测试赛季"));
                Assert.That(res.GetProperty("milestones").GetArrayLength(), Is.EqualTo(1));
                Assert.That(res.GetProperty("recommendation").GetProperty("nextBestActions").GetArrayLength(), Is.EqualTo(1));
            }

            string toggleMsRaw = await dispatcher.DispatchJsonAsync("""{"id":2,"method":"season.toggleMilestone","params":{"id":"ms-1","completed":true}}""");
            using (var doc = JsonDocument.Parse(toggleMsRaw))
            {
                var res = doc.RootElement.GetProperty("result");
                Assert.That(res.GetProperty("recommendation").GetProperty("completedCount").GetInt32(), Is.EqualTo(1));
                Assert.That(res.GetProperty("milestones")[0].GetProperty("completed").GetBoolean(), Is.True);
            }

            // 2. settings.*
            string settingsGetRaw = await dispatcher.DispatchJsonAsync("""{"id":3,"method":"settings.getAll"}""");
            using (var doc = JsonDocument.Parse(settingsGetRaw))
            {
                var res = doc.RootElement.GetProperty("result");
                Assert.That(res.GetProperty("general").GetProperty("selectedAppLanguage").GetString(), Is.EqualTo("zh-CN"));
                Assert.That(res.GetProperty("hotkeys").GetArrayLength(), Is.EqualTo(10));
            }

            string settingsUpdRaw = await dispatcher.DispatchJsonAsync("""{"id":4,"method":"settings.update","params":{"patch":{"isTopMost":true,"ocrEngineType":"RapidOcrV6"}}}""");
            using (var doc = JsonDocument.Parse(settingsUpdRaw))
            {
                var res = doc.RootElement.GetProperty("result");
                Assert.That(res.GetProperty("general").GetProperty("isTopMost").GetBoolean(), Is.True);
                Assert.That(res.GetProperty("ocr").GetProperty("ocrEngineType").GetString(), Is.EqualTo("RapidOcrV6"));
                Assert.That(topMostState, Is.True);
            }

            string hkRaw = await dispatcher.DispatchJsonAsync("""{"id":5,"method":"settings.updateHotkey","params":{"id":"quickHud","isEnabled":true,"modifiers":"Ctrl+Alt","key":"F10"}}""");
            using (var doc = JsonDocument.Parse(hkRaw))
            {
                var quick = doc.RootElement.GetProperty("result").GetProperty("hotkeys")
                    .EnumerateArray().First(h => h.GetProperty("id").GetString() == "quickHud");
                Assert.That(quick.GetProperty("key").GetString(), Is.EqualTo("F10"));
                Assert.That(quick.GetProperty("display").GetString(), Is.EqualTo("Ctrl + Alt + F10"));
            }

            // 3. telemetry.*
            perfService.RecordOcrLatencyMs(42);
            await dispatcher.DispatchJsonAsync("""{"id":6,"method":"telemetry.perfControl","params":{"action":"sample"}}""");
            string farmLapRaw = await dispatcher.DispatchJsonAsync("""{"id":7,"method":"telemetry.farmingControl","params":{"action":"lap"}}""");
            using (var doc = JsonDocument.Parse(farmLapRaw))
            {
                var res = doc.RootElement.GetProperty("result");
                Assert.That(res.GetProperty("farming").GetProperty("lapCount").GetInt32(), Is.EqualTo(1));
                Assert.That(res.GetProperty("performance").GetProperty("recentOcrLatencies")[0].GetInt32(), Is.EqualTo(42));
            }

            // 4. trade.*
            string sampleAffixId = affixManager.Affixes.First(a => !string.IsNullOrWhiteSpace(a.Description)).IdName;
            string tradeAddRaw = await dispatcher.DispatchJsonAsync(JsonSerializer.Serialize(new
            {
                id = 8,
                method = "trade.add",
                @params = new
                {
                    itemType = "ring",
                    value = "5B Gold",
                    affixes = new[] { new { id = sampleAffixId, isGreater = true } }
                }
            }));
            using (var doc = JsonDocument.Parse(tradeAddRaw))
            {
                var items = doc.RootElement.GetProperty("result").GetProperty("items");
                Assert.That(items.GetArrayLength(), Is.EqualTo(1));
                Assert.That(items[0].GetProperty("value").GetString(), Is.EqualTo("5B Gold"));
            }

            string tradeDelRaw = await dispatcher.DispatchJsonAsync("""{"id":9,"method":"trade.delete","params":{"index":0}}""");
            using (var doc = JsonDocument.Parse(tradeDelRaw))
            {
                Assert.That(doc.RootElement.GetProperty("result").GetProperty("items").GetArrayLength(), Is.EqualTo(0));
            }

            // 5. events.getWorldEvents & tools.*
            string eventsRaw = await dispatcher.DispatchJsonAsync("""{"id":10,"method":"events.getWorldEvents"}""");
            using (var doc = JsonDocument.Parse(eventsRaw))
            {
                var res = doc.RootElement.GetProperty("result");
                Assert.That(res.GetProperty("helltide").GetProperty("countdownText").GetString(), Is.Not.Empty);
                Assert.That(res.GetProperty("worldBoss").GetProperty("detail").GetString(), Is.Not.Empty);
            }

            string cmpRaw = await dispatcher.DispatchJsonAsync("""{"id":11,"method":"tools.compare.control","params":{"action":"auto"}}""");
            using (var doc = JsonDocument.Parse(cmpRaw))
            {
                Assert.That(doc.RootElement.GetProperty("result").GetProperty("captureMode").GetString(), Is.EqualTo("AutoAlternate"));
            }

            string bossRaw = await dispatcher.DispatchJsonAsync("""{"id":12,"method":"tools.bossParty.action","params":{"action":"recordTurn"}}""");
            using (var doc = JsonDocument.Parse(bossRaw))
            {
                Assert.That(doc.RootElement.GetProperty("result").GetProperty("state").GetProperty("totalRuns").GetInt32(), Is.EqualTo(1));
            }

            string sampleRuneId = affixManager.Runes.First(r => !string.IsNullOrWhiteSpace(r.IdName)).IdName;
            string runeRaw = await dispatcher.DispatchJsonAsync(JsonSerializer.Serialize(new
            {
                id = 13,
                method = "tools.runes.setOwnedCount",
                @params = new { runeId = sampleRuneId, count = 6 }
            }));
            using (var doc = JsonDocument.Parse(runeRaw))
            {
                var entry = doc.RootElement.GetProperty("result").GetProperty("entries")
                    .EnumerateArray().First(e => e.GetProperty("runeId").GetString() == sampleRuneId);
                Assert.That(entry.GetProperty("ownedCount").GetInt32(), Is.EqualTo(6));
            }
        }
        finally
        {
            try { Directory.Delete(tempDir, true); } catch { }
            RestoreConfigFiles(backup);
            try
            {
                if (settingsBackup != null)
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(settingsPath)!);
                    File.WriteAllBytes(settingsPath, settingsBackup);
                }
                else if (File.Exists(settingsPath))
                {
                    File.Delete(settingsPath);
                }
            }
            catch { }
        }
    }

    [Test]
    public async Task AdvisorAndSnapshotComparisonHandlersWorkEndToEnd()
    {
        var backup = SnapshotConfigFiles();
        string tempDir = Path.Combine(Path.GetTempPath(), $"d4c-advisor-test-{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);

        try
        {
            var settingsManager = new SettingsManager
            {
                Settings = new SettingsD4
                {
                    SelectedAppLanguage = "zh-CN",
                    SelectedAffixLanguage = "zhCN",
                    SelectedAffixPreset = "TestBuild - V1"
                }
            };
            IAffixManager affixManager = new AffixManager(NullLogger<AffixManager>.Instance, settingsManager);
            var preset = new AffixPreset
            {
                Name = "TestBuild - V1",
                SourceSite = "D2Core",
                SourceBuildId = "B1",
                SourceVariantName = "V1",
                TargetSections = new BuildSections(Paragon: "#1 起始面板（核心雕塑）")
            };
            affixManager.AffixPresets.Add(preset);
            settingsManager.Settings.SelectedAffixPreset = preset.Name;

            using var snapshotService = new CharacterSnapshotService(
                affixManager,
                Path.Combine(tempDir, "CharacterSnapshot.json"));
            snapshotService.UpsertSlot(new EquippedItemSnapshot
            {
                SlotKey = "helm",
                ItemType = "Helm",
                ItemRarity = "Legendary",
                ItemPower = 900,
                Affixes = [new SnapshotAffix { Id = "Intelligence", DisplayName = "智力", Value = 140 }]
            });

            string copiedText = string.Empty;
            var dispatcher = new WebRpcDispatcher(NullLogger<WebRpcDispatcher>.Instance);
            new SnapshotRpcHandler(snapshotService, affixManager, settingsManager).RegisterAll(dispatcher);
            using var advisor = new AdvisorRpcHandler(
                snapshotService,
                affixManager,
                settingsManager,
                null,
                text => copiedText = text);
            advisor.RegisterAll(dispatcher);

            string diagRaw = await dispatcher.DispatchJsonAsync("""{"id":1,"method":"snapshot.getDiagnostics"}""");
            using (var doc = JsonDocument.Parse(diagRaw))
            {
                var res = doc.RootElement.GetProperty("result");
                Assert.That(res.GetProperty("targetSections").GetProperty("paragon").GetString(), Does.Contain("起始面板"));
                Assert.That(res.GetProperty("textReport").GetString(), Is.Not.Empty);
            }

            string wrongProfile = await dispatcher.DispatchJsonAsync("""{"id":10,"method":"advisor.saveManualSections","params":{"profile":"other-profile","skills":"禁止串档"}}""");
            Assert.That(wrongProfile, Does.Contain("error"));
            Assert.That(snapshotService.GetSnapshotCopy().ManualSections.Skills, Is.Not.EqualTo("禁止串档"));
            string stale = await dispatcher.DispatchJsonAsync("""{"id":11,"method":"advisor.confirmPageDraft","params":{"pageIndex":1,"sourceDraft":"old","text":"stale"}}""");
            Assert.That(stale, Does.Contain("error"));
            var oversized = await dispatcher.DispatchJsonAsync(JsonSerializer.Serialize(new
            {
                id = 12, method = "advisor.saveManualSections", @params = new { skills = new string('a', 4001) }
            }));
            Assert.That(oversized, Does.Contain("error"));

            string saveRaw = await dispatcher.DispatchJsonAsync(JsonSerializer.Serialize(new
            {
                id = 2,
                method = "advisor.saveManualSections",
                @params = new { skills = "暴风雪 5/5", paragon = "实机1盘已点满" }
            }));
            using (var doc = JsonDocument.Parse(saveRaw))
            {
                var sec = doc.RootElement.GetProperty("result").GetProperty("manualSections");
                Assert.That(sec.GetProperty("skills").GetString(), Is.EqualTo("暴风雪 5/5"));
                Assert.That(sec.GetProperty("paragon").GetString(), Is.EqualTo("实机1盘已点满"));
            }

            string promptRaw = await dispatcher.DispatchJsonAsync(JsonSerializer.Serialize(new
            {
                id = 3,
                method = "advisor.generatePrompt",
                @params = new { presetName = preset.Name, detail = "Comparison", focus = "FullBuild", context = "请帮看头盔怎么洗" }
            }));
            using (var doc = JsonDocument.Parse(promptRaw))
            {
                string prompt = doc.RootElement.GetProperty("result").GetProperty("prompt").GetString() ?? string.Empty;
                Assert.That(prompt, Does.Contain("请帮看头盔怎么洗"));
                Assert.That(prompt, Does.Contain("实机1盘已点满"));
            }

            string copyRaw = await dispatcher.DispatchJsonAsync("""{"id":4,"method":"advisor.copyPrompt","params":{}}""");
            using (var doc = JsonDocument.Parse(copyRaw))
            {
                Assert.That(doc.RootElement.GetProperty("result").GetProperty("copied").GetBoolean(), Is.True);
                Assert.That(copiedText, Does.Contain("TestBuild - V1"));
            }

            string reportCopyRaw = await dispatcher.DispatchJsonAsync("""{"id":5,"method":"advisor.copyGapReport","params":{}}""");
            using (var doc = JsonDocument.Parse(reportCopyRaw))
            {
                Assert.That(doc.RootElement.GetProperty("result").GetProperty("copied").GetBoolean(), Is.True);
                Assert.That(copiedText, Is.Not.Empty);
            }
        }
        finally
        {
            try { Directory.Delete(tempDir, true); } catch { }
            RestoreConfigFiles(backup);
        }
    }

    private sealed class FakeOverlayRuntimeBridge : IOverlayRuntimeBridge
    {
        public bool IsEnabled { get; set; }
        public bool QuickHudOpen { get; set; }
        public string? LastOpenedTarget { get; private set; }
        public string? LastFeedbackNote { get; private set; }

        public OverlayRuntimeStateDto GetState() => new(
            IsEnabled,
            false,
            "Show All",
            QuickHudOpen,
            false,
            false);

        public OverlayRuntimeStateDto ToggleOverlay()
        {
            IsEnabled = !IsEnabled;
            return GetState();
        }

        public void OpenToolWindow(string target)
        {
            LastOpenedTarget = target;
            if (target == "quickhud")
                QuickHudOpen = !QuickHudOpen;
        }

        public OcrFeedbackCaptureResult RecordFeedback(string note)
        {
            LastFeedbackNote = note;
            return new OcrFeedbackCaptureResult(true, 1, "Logging/OcrFeedback/test", "Recorded");
        }
    }

    private sealed class NoopHttpClientHandler : IHttpClientHandler
    {
        public Task<string> GetRequest(string uri) => Task.FromResult(string.Empty);
        public Task DownloadZip(string uri) => Task.CompletedTask;
        public Task DownloadZipSystemPreset(string uri) => Task.CompletedTask;
    }

    [Test]
    public async Task OverlayRpcHandlerControlsRuntimeAndValidatesTargets()
    {
        var bridge = new FakeOverlayRuntimeBridge();
        var dispatcher = new WebRpcDispatcher(NullLogger<WebRpcDispatcher>.Instance);
        new OverlayRpcHandler(bridge).RegisterAll(dispatcher);

        string initialRaw = await dispatcher.DispatchJsonAsync("""{"id":1,"method":"overlay.getState"}""");
        using (var doc = JsonDocument.Parse(initialRaw))
        {
            Assert.That(doc.RootElement.GetProperty("result").GetProperty("isEnabled").GetBoolean(), Is.False);
        }

        string toggleRaw = await dispatcher.DispatchJsonAsync("""{"id":2,"method":"overlay.toggle"}""");
        using (var doc = JsonDocument.Parse(toggleRaw))
        {
            Assert.That(doc.RootElement.GetProperty("result").GetProperty("isEnabled").GetBoolean(), Is.True);
        }

        string openRaw = await dispatcher.DispatchJsonAsync("""{"id":3,"method":"overlay.openToolWindow","params":{"target":"quickHud"}}""");
        using (var doc = JsonDocument.Parse(openRaw))
        {
            Assert.That(bridge.LastOpenedTarget, Is.EqualTo("quickhud"));
            Assert.That(doc.RootElement.GetProperty("result").GetProperty("opened").GetString(), Is.EqualTo("quickHud"));
            Assert.That(doc.RootElement.GetProperty("result").GetProperty("state").GetProperty("isQuickHudOpen").GetBoolean(), Is.True);
        }

        string feedbackRaw = await dispatcher.DispatchJsonAsync("""{"id":4,"method":"overlay.recordFeedback","params":{"note":"CommandPalette"}}""");
        using (var doc = JsonDocument.Parse(feedbackRaw))
        {
            Assert.That(bridge.LastFeedbackNote, Is.EqualTo("CommandPalette"));
            Assert.That(doc.RootElement.GetProperty("result").GetProperty("success").GetBoolean(), Is.True);
        }

        string badRaw = await dispatcher.DispatchJsonAsync("""{"id":5,"method":"overlay.openToolWindow","params":{"target":"nope"}}""");
        using (var doc = JsonDocument.Parse(badRaw))
        {
            Assert.That(doc.RootElement.GetProperty("error").GetProperty("code").GetString(), Is.EqualTo(WebRpcErrorCodes.InvalidParams));
        }
    }

    [Test]
    public void ReleaseManagerParsesForkAndUpstreamVersionTags()
    {
        Assert.That(ReleaseManager.TryParseTagVersion("zh-cn-v5.8.7", out var v1), Is.True);
        Assert.That(v1, Is.EqualTo(new Version(5, 8, 7, 0)));

        Assert.That(ReleaseManager.TryParseTagVersion("zh-cn-v5.6.2-1", out var v2), Is.True);
        Assert.That(v2, Is.EqualTo(new Version(5, 6, 2, 1)));

        Assert.That(ReleaseManager.TryParseTagVersion("v5.6.3.0", out var v3), Is.True);
        Assert.That(v3, Is.EqualTo(new Version(5, 6, 3, 0)));

        Assert.That(ReleaseManager.TryParseTagVersion("zh-cn-web-tooltip-perf-2026-12-15", out _), Is.False);
        Assert.That(ReleaseManager.TryParseTagVersion(null, out _), Is.False);

        var settingsManager = new SettingsManager { Settings = new SettingsD4 { CheckForUpdates = false } };
        var rm = new ReleaseManager(NullLogger<ReleaseManager>.Instance, new NoopHttpClientHandler(), settingsManager);
        Assert.That(rm.Repository, Is.EqualTo("https://api.github.com/repos/qingkongyumian/Diablo4Companion/releases"));

        rm.Releases.AddRange(
        [
            new Release { Version = "zh-cn-web-tooltip-perf-2026-12-15" },
            new Release { Version = "zh-cn-v5.8.6" },
            new Release { Version = "zh-cn-v5.8.9", Draft = true },
            new Release { Version = "zh-cn-v5.8.8", HtmlUrl = "https://github.com/qingkongyumian/Diablo4Companion/releases/tag/zh-cn-v5.8.8" }
        ]);

        var latest = rm.GetLatestRelease(new Version(5, 8, 7, 0));
        Assert.That(latest, Is.Not.Null);
        Assert.That(latest!.Version, Is.EqualTo("zh-cn-v5.8.8"));
        Assert.That(rm.GetLatestRelease(new Version(5, 8, 8, 0)), Is.Null);
    }
}
