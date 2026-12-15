using D4Companion.Constants;
using D4Companion.Entities;
using D4Companion.Interfaces;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;

namespace D4Companion.WebBridge.Handlers
{
    public sealed class TradeRpcHandler
    {
        private readonly ITradeItemManager _tradeItemManager;
        private readonly IAffixManager _affixManager;
        private readonly ISettingsManager _settingsManager;

        private static readonly (string Key, string Label)[] SlotLabels =
        [
            (ItemTypeConstants.Helm, "头盔"),
            (ItemTypeConstants.Chest, "胸甲"),
            (ItemTypeConstants.Gloves, "手套"),
            (ItemTypeConstants.Pants, "裤子"),
            (ItemTypeConstants.Boots, "靴子"),
            (ItemTypeConstants.Amulet, "项链"),
            (ItemTypeConstants.Ring, "戒指"),
            (ItemTypeConstants.Weapon, "武器"),
            (ItemTypeConstants.Ranged, "远程"),
            (ItemTypeConstants.Offhand, "副手")
        ];

        public TradeRpcHandler(
            ITradeItemManager tradeItemManager,
            IAffixManager affixManager,
            ISettingsManager settingsManager)
        {
            _tradeItemManager = tradeItemManager ?? throw new ArgumentNullException(nameof(tradeItemManager));
            _affixManager = affixManager ?? throw new ArgumentNullException(nameof(affixManager));
            _settingsManager = settingsManager ?? throw new ArgumentNullException(nameof(settingsManager));
        }

        public void RegisterAll(WebRpcDispatcher dispatcher)
        {
            ArgumentNullException.ThrowIfNull(dispatcher);
            dispatcher.RegisterSync("trade.list", _ => ListTradeItems());
            dispatcher.RegisterSync("trade.add", AddTradeItem);
            dispatcher.RegisterSync("trade.update", UpdateTradeItem);
            dispatcher.RegisterSync("trade.delete", DeleteTradeItem);
            dispatcher.RegisterSync("trade.setOverlayEnabled", SetOverlayEnabled);
        }

        private object ListTradeItems()
        {
            var items = _tradeItemManager.TradeItems.Select((item, index) =>
            {
                string typeKey = (item.Type?.Type ?? string.Empty).Trim().ToLowerInvariant();
                string slotLabel = SlotLabels.FirstOrDefault(s => string.Equals(s.Key, typeKey, StringComparison.OrdinalIgnoreCase)).Label;
                if (string.IsNullOrWhiteSpace(slotLabel))
                    slotLabel = !string.IsNullOrWhiteSpace(item.Type?.Name) ? item.Type.Name : (typeKey.Length > 0 ? typeKey : "未知部位");

                return new
                {
                    index,
                    itemType = typeKey,
                    itemTypeName = slotLabel,
                    value = item.Value ?? string.Empty,
                    affixes = item.Affixes.Select(a => new
                    {
                        id = a.Id,
                        description = ResolveAffixDescription(a.Id),
                        isGreater = a.IsGreater
                    }).ToList()
                };
            }).ToList();

            return new
            {
                enabled = _settingsManager.Settings.IsTradeOverlayEnabled,
                slots = SlotLabels.Select(s => new { key = s.Key, label = s.Label }).ToList(),
                items
            };
        }

        private object AddTradeItem(JsonElement? parameters)
        {
            string itemType = (RpcParamReader.ReadString(parameters, "itemType") ?? ItemTypeConstants.Ring).Trim().ToLowerInvariant();
            string value = (RpcParamReader.ReadString(parameters, "value") ?? string.Empty).Trim();
            var affixes = ParseAffixes(parameters);

            if (affixes.Count == 0)
                throw new WebRpcException(WebRpcErrorCodes.InvalidParams, "请至少选择一条目标交易词缀。");

            string slotLabel = SlotLabels.FirstOrDefault(s => string.Equals(s.Key, itemType, StringComparison.OrdinalIgnoreCase)).Label;
            var newItem = new TradeItem
            {
                Type = new TradeItemType
                {
                    Type = itemType,
                    Name = string.IsNullOrWhiteSpace(slotLabel) ? itemType : slotLabel,
                    Image = $"{itemType}.png"
                },
                Value = string.IsNullOrWhiteSpace(value) ? "高价值关注" : value,
                Affixes = affixes
            };

            _tradeItemManager.TradeItems.Add(newItem);
            _tradeItemManager.SaveTradeItems(_tradeItemManager.TradeItems);
            return ListTradeItems();
        }

        private object UpdateTradeItem(JsonElement? parameters)
        {
            int index = RpcParamReader.ReadInt(parameters, "index") ?? -1;
            if (index < 0 || index >= _tradeItemManager.TradeItems.Count)
                throw new WebRpcException(WebRpcErrorCodes.InvalidParams, "交易条目索引无效。");

            var target = _tradeItemManager.TradeItems[index];
            string? itemType = RpcParamReader.ReadString(parameters, "itemType");
            if (!string.IsNullOrWhiteSpace(itemType))
            {
                string key = itemType.Trim().ToLowerInvariant();
                string slotLabel = SlotLabels.FirstOrDefault(s => string.Equals(s.Key, key, StringComparison.OrdinalIgnoreCase)).Label;
                target.Type = new TradeItemType
                {
                    Type = key,
                    Name = string.IsNullOrWhiteSpace(slotLabel) ? key : slotLabel,
                    Image = $"{key}.png"
                };
            }

            string? value = RpcParamReader.ReadString(parameters, "value");
            if (value != null)
                target.Value = value.Trim();

            var parsedAffixes = ParseAffixes(parameters);
            if (parsedAffixes.Count > 0)
                target.Affixes = parsedAffixes;

            _tradeItemManager.SaveTradeItems(_tradeItemManager.TradeItems);
            return ListTradeItems();
        }

        private object DeleteTradeItem(JsonElement? parameters)
        {
            int index = RpcParamReader.ReadInt(parameters, "index") ?? -1;
            if (index < 0 || index >= _tradeItemManager.TradeItems.Count)
                throw new WebRpcException(WebRpcErrorCodes.InvalidParams, "交易条目索引无效。");

            _tradeItemManager.TradeItems.RemoveAt(index);
            _tradeItemManager.SaveTradeItems(_tradeItemManager.TradeItems);
            return ListTradeItems();
        }

        private object SetOverlayEnabled(JsonElement? parameters)
        {
            bool enabled = RpcParamReader.ReadBool(parameters, "enabled") ?? !_settingsManager.Settings.IsTradeOverlayEnabled;
            _settingsManager.Settings.IsTradeOverlayEnabled = enabled;
            _settingsManager.SaveSettings();
            return ListTradeItems();
        }

        private string ResolveAffixDescription(string affixId)
        {
            if (string.IsNullOrWhiteSpace(affixId)) return string.Empty;
            string desc = _affixManager.GetAffixDescription(affixId);
            if (!string.IsNullOrWhiteSpace(desc)) return desc;
            return _affixManager.GetAffixInfoByIdName(affixId)?.Description ?? affixId;
        }

        private static List<ItemAffix> ParseAffixes(JsonElement? parameters)
        {
            var result = new List<ItemAffix>();
            if (parameters is not { ValueKind: JsonValueKind.Object } obj ||
                !obj.TryGetProperty("affixes", out var arr) ||
                arr.ValueKind != JsonValueKind.Array)
            {
                return result;
            }

            foreach (var el in arr.EnumerateArray())
            {
                if (el.ValueKind != JsonValueKind.Object) continue;
                string id = el.TryGetProperty("id", out var idEl) && idEl.ValueKind == JsonValueKind.String
                    ? (idEl.GetString() ?? string.Empty).Trim()
                    : string.Empty;
                if (string.IsNullOrWhiteSpace(id)) continue;

                bool isGreater = el.TryGetProperty("isGreater", out var gaEl) && gaEl.ValueKind == JsonValueKind.True;
                result.Add(new ItemAffix
                {
                    Id = id,
                    IsGreater = isGreater
                });
            }

            return result;
        }
    }
}
