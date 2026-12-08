using D4Companion.Constants;
using D4Companion.Entities;
using D4Companion.Services;
using System;
using System.Globalization;
using System.Windows.Data;

namespace D4Companion.Converters
{
    /// <summary>
    /// Maps Diablo IV catalog items (Uniques, Aspects, Sigils) to their authentic in-game PNG asset paths.
    /// </summary>
    public sealed class DiabloAssetIconConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture) => value switch
        {
            UniqueInfo unique => LootChecklist.GetUniqueItemType(unique.IdName) switch
            {
                ItemTypeConstants.Helm => "/Images/head_icon.png",
                ItemTypeConstants.Chest => "/Images/torso_icon.png",
                ItemTypeConstants.Gloves => "/Images/hands_icon.png",
                ItemTypeConstants.Pants => "/Images/legs_icon.png",
                ItemTypeConstants.Boots => "/Images/feet_icon.png",
                ItemTypeConstants.Amulet => "/Images/neck_icon.png",
                ItemTypeConstants.Ring => "/Images/ring_icon.png",
                ItemTypeConstants.Offhand => "/Images/offhand_icon.png",
                ItemTypeConstants.Ranged => "/Images/ranged_icon.png",
                ItemTypeConstants.Weapon => "/Images/mainhand_icon.png",
                _ => "/Images/unique_icon.png"
            },
            AspectInfo aspect => aspect.Category switch
            {
                "FILTER_Legendary_Offensive" => "/Images/mainhand_icon.png",
                "FILTER_Legendary_Defensive" => "/Images/offhand_icon.png",
                "FILTER_Legendary_Movement" => "/Images/feet_icon.png",
                "FILTER_Legendary_Resource" => "/Images/ring_icon.png",
                "FILTER_Legendary_Utility" => "/Images/aspect_codex.png",
                _ => "/Images/aspect_icon.png"
            },
            SigilInfo sigil => sigil.Type switch
            {
                "Dungeon" => "/Images/filter_icon_dungeon_loc_on.png",
                "Positive" => "/Images/filter_icon_dungeon_pos_on.png",
                "Minor" => "/Images/filter_icon_dungeon_neg1_on.png",
                "Major" => "/Images/filter_icon_dungeon_neg2_on.png",
                _ => "/Images/sigil_icon.png"
            },
            _ => "/Images/unique_icon.png"
        };

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
            => throw new NotSupportedException();
    }
}
