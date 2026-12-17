using Glass.Core;
using Glass.Core.Logging;
using Glass.Data.Models;
using Glass.Data.Repositories;
using Glass.Network.Protocol;
using Glass.Network.Protocol.Fields;
using System.Printing;
using System.Windows;

namespace Glass.Network.Handlers;

///////////////////////////////////////////////////////////////////////////////////////////////
// HandleInventory
//
// Handles OP_Inventory packets.  
///////////////////////////////////////////////////////////////////////////////////////////////
public class HandleInventory : OpcodeHandler
{
    private readonly GateDefinitionHandle _top_level_gate;

    private readonly SlotId _Item_String_Slot;                      // 1
    private readonly SlotId _Current_Stack_Size_Slot;               // 2
    private readonly SlotId _ContainerType_Slot;                    // 3
    private readonly SlotId _Storage_Slot_Location_Slot;            // 4
    private readonly SlotId _SubPosition_Slot;                      // 5
    private readonly SlotId _AugPosition_Slot;                      // 6
    private readonly SlotId _Field_7_Slot;
    private readonly SlotId _Field_8_Slot;
    private readonly SlotId _Field_9_Slot;
    private readonly SlotId _Field_10_Slot;
    private readonly SlotId _Field_11_Slot;
    private readonly SlotId _Remaining_Charges_Slot;
    private readonly SlotId _IsAttuned_Slot;
    private readonly SlotId _Field_14_Slot;
    private readonly SlotId _Field_15_Slot;
    private readonly SlotId _Field_16_Slot;
    private readonly SlotId _Field_17_Slot;
    private readonly SlotId _Is_Evolving_Slot;
    private readonly SlotId _Field_19_Slot;
    private readonly SlotId _Field_20_Slot;
    private readonly SlotId _Field_21_Slot;
    private readonly SlotId _Field_22_Slot;
    private readonly SlotId _Field_23_Slot;
    private readonly SlotId _Field_24_Slot;
    private readonly SlotId _IsCopied_Slot;
    private readonly SlotId _Field_26_Slot;
    private readonly SlotId _Field_27_Slot;
    private readonly SlotId _Item_Type2_Slot;
    private readonly SlotId _Item_Name_Slot;
    private readonly SlotId _Item_Lore_Slot;
    private readonly SlotId _ITFile_Slot;
    private readonly SlotId _DF_4_Slot;
    private readonly SlotId _Item_ID_Slot;
    private readonly SlotId _Weight_Slot;
    private readonly SlotId _DF_7_Slot;
    private readonly SlotId _Tradeable_Slot;
    private readonly SlotId _Attuneable_Slot;
    private readonly SlotId _Size_Slot;
    private readonly SlotId _Usable_Slot_Mask;
    private readonly SlotId _Cost_Slot;
    private readonly SlotId _Icon_ID_Slot;
    private readonly SlotId _DF_13_Slot;
    private readonly SlotId _Is_Tradeskill_Slot;
    private readonly SlotId _Save_Cold_Slot;
    private readonly SlotId _Save_Disease_Slot;
    private readonly SlotId _Save_Poison_Slot;
    private readonly SlotId _Save_Magic_Slot;
    private readonly SlotId _Save_Fire_Slot;
    private readonly SlotId _Save_Corruption_Slot;
    private readonly SlotId _Plus_Strength_Slot;
    private readonly SlotId _Plus_Stamina_Slot;
    private readonly SlotId _Plus_Agility_Slot;
    private readonly SlotId _Plus_Dexterity_Slot;
    private readonly SlotId _Plus_Charisma_Slot;
    private readonly SlotId _Plus_Intelligence_Slot;
    private readonly SlotId _Plus_Wisdom_Slot;
    private readonly SlotId _Plus_HP_Slot;
    private readonly SlotId _Plus_Mana_Slot;
    private readonly SlotId _Plus_Endurance_Slot;
    private readonly SlotId _Plus_AC_Slot;
    private readonly SlotId _HP_Regen_Slot;
    private readonly SlotId _Mana_Regen_Slot;
    private readonly SlotId _Unknown_66_Slot;
    private readonly SlotId _Class_Mask_Slot;
    private readonly SlotId _Race_Mask_Slot;
    private readonly SlotId _Deity_Slot;
    private readonly SlotId _Skill_Percent_Change_Slot;
    private readonly SlotId _Skill_Max_Change_Slot;
    private readonly SlotId _Skill_Slot;
    private readonly SlotId _Field_124_Slot;
    private readonly SlotId _Field_128_Slot;
    private readonly SlotId _Field_12C_Slot;
    private readonly SlotId _Field_134_Slot;
    private readonly SlotId _Field_130_Slot;
    private readonly SlotId _Is_Magic_Slot;
    private readonly SlotId _Food_Drink_Value_Slot;
    private readonly SlotId _Required_Level_Slot;
    private readonly SlotId _Recommended_Level_Slot;
    private readonly SlotId _Bard_Value_Slot;
    private readonly SlotId _Field_13C_Slot;
    private readonly SlotId _Light_Slot;
    private readonly SlotId _Weapon_Delay_Slot;
    private readonly SlotId _Elemental_Dmg_Type_Slot;
    private readonly SlotId _Elemental_Dmg_Amount_Slot;
    private readonly SlotId _Weapon_Range_Slot;
    private readonly SlotId _Base_Damage_Slot;
    private readonly SlotId _Color_Slot;
    private readonly SlotId _Prestige_Slot;
    private readonly SlotId _Item_Type1_Slot;
    private readonly SlotId _Material_Slot;
    private readonly SlotId _Field_19C_Slot;
    private readonly SlotId _Field_198_Slot;
    private readonly SlotId _Field_1A0_Slot;
    private readonly SlotId _Material2_Slot;
    private readonly SlotId _Field_21C_Slot;
    private readonly SlotId _Field_52C_Slot;
    private readonly SlotId _Field_530_Slot;
    private readonly SlotId _CharmFileID_Slot;
    private readonly SlotId _CharmFileName_Slot;
    private readonly SlotId _AugValue_Slot;
    private readonly SlotId _Field_1DC_Slot;
    private readonly SlotId _AugRestriction_Slot;
    private readonly SlotId _Augment_Type_Slot;
    private readonly SlotId _Augment_Visible_Slot;
    private readonly SlotId _Augment_Unknown_Slot;
    private readonly SlotId _LDON_Sold_Slot;
    private readonly SlotId _LDON_Theme_Slot;
    private readonly SlotId _LDON_Price_Slot;
    private readonly SlotId _Field_1F4_Slot;
    private readonly SlotId _Field_1F8_Slot;
    private readonly SlotId _Bag_Type_Slot;
    private readonly SlotId _Bag_Space_Slot;
    private readonly SlotId _Bag_Size_Slot;
    private readonly SlotId _Weight_Reduction_Slot;
    private readonly SlotId _Field_540_Slot;
    private readonly SlotId _Field_541_Slot;
    private readonly SlotId _String_542_Slot;
    private readonly SlotId _Lore_Group_Slot;
    private readonly SlotId _Field_F4_Slot;
    private readonly SlotId _Tribute_Slot;
    private readonly SlotId _FV_Nodrop_Slot;
    private readonly SlotId _Plus_Attack_Slot;
    private readonly SlotId _Haste_Slot;
    private readonly SlotId _Field_564_Slot;
    private readonly SlotId _Aug_Distiller_Needed;
    private readonly SlotId _Field_584_Slot;
    private readonly SlotId _Field_588_Slot;
    private readonly SlotId _Field_58C_Slot;
    private readonly SlotId _Field_58D_Slot;
    private readonly SlotId _Max_Stack_Size_Slot;
    private readonly SlotId _Field_594_Slot;
    private readonly SlotId _Field_5A9_Slot;
    private readonly SlotId _Blob_4DC_Slot;
    private readonly SlotId _Effect_SpellId_Slot;
    private readonly SlotId _Effect_Level2_Slot;
    private readonly SlotId _Effect_Type_Slot;
    private readonly SlotId _Effect_Level_Slot;
    private readonly SlotId _Effect_Max_Charges_Slot;
    private readonly SlotId _Effect_Casttime_Slot;
    private readonly SlotId _Effect_Recasttime_Slot;
    private readonly SlotId _Effect_Recasttype_Slot;
    private readonly SlotId _Effect_Recastdelay_Slot;
    private readonly SlotId _Effect_Name_Slot;
    private readonly SlotId _Effect_Unknown7_Slot;
    private readonly SlotId _Field_5A0_Slot;
    private readonly SlotId _Field_5A8_Slot;
    private readonly SlotId _Field_598_Slot;
    private readonly SlotId _Purity_Slot;
    private readonly SlotId _Backstab_Damage_Slot;  // 140
    private readonly SlotId _Heroic_Strength_Slot;
    private readonly SlotId _Heroic_Intelligence_Slot;
    private readonly SlotId _Heroic_Wisdom_Slot;
    private readonly SlotId _Heroic_Agility_Slot;
    private readonly SlotId _Heroic_Dexterity_Slot;
    private readonly SlotId _Heroic_Stamina_Slot;
    private readonly SlotId _Heroic_Charisma_Slot;
    private readonly SlotId _Heal_Amount_Slot;
    private readonly SlotId _Spell_Damage_Slot;
    private readonly SlotId _Clairvoyance; // 150
    private readonly SlotId _Field_5b0_Slot;
    private readonly SlotId _Field_5b4_Slot;
    private readonly SlotId _Field_5A4_Slot;
    private readonly SlotId _Field_D3_Slot;
    private readonly SlotId _Placeable2;
    private readonly SlotId _Field_5bC_Slot;
    private readonly SlotId _Field_5C0_Slot;
    private readonly SlotId _Field_5C4_Slot;
    private readonly SlotId _Field_5C8_Slot;
    private readonly SlotId _Field_5CC_Slot;  // 160
    private readonly SlotId _Field_5D0_Slot;
    private readonly SlotId _Field_5D4_Slot;
    private readonly SlotId _String_5D8_Slot;
    private readonly SlotId _Field_614_Slot;
    private readonly SlotId _Field_5F8_Slot;
    private readonly SlotId _Field_5FC_Slot;
    private readonly SlotId _Field_5FD_Slot;
    private readonly SlotId _Field_600_Slot;
    private readonly SlotId _Field_604_Slot;
    private readonly SlotId _Field_608_Slot; // 170
    private readonly SlotId _Field_60C_Slot;
    private readonly SlotId _Field_610_Slot;
    private readonly SlotId _Field_65C_Slot;
    // 4byte fields
    private readonly SlotId _Field_D4_Slot;
    private readonly SlotId _Field_D5_Slot;
    private readonly SlotId _Field_D6_Slot;
    private readonly SlotId _Field_D7_Slot;
    private readonly SlotId _Field_D8_Slot;
    private readonly SlotId _Field_DC_Slot;  // 180
    private readonly SlotId _Field_DD_Slot;
    private readonly SlotId _Field_DE_Slot;
    private readonly SlotId _Field_DF_Slot;
    private readonly SlotId _Field_E0_Slot;
    private readonly SlotId _Field_E4_Slot;
    private readonly SlotId _Field_184_Slot;
    private readonly SlotId _Field_188_Slot;
    private readonly SlotId _Field_F0_Slot;
    private readonly SlotId _Field_F5_Slot;
    private readonly SlotId _Field_618_Slot;  // 190
    private readonly SlotId _String_61C_Slot;
    private readonly SlotId _Child_Count_Slot;
    private readonly SlotId _Field_2C_Slot;
    private readonly SlotId _Field_30_Slot;
    private readonly SlotId _Field_48_Slot;  // 199

    private readonly SlotId _Field_Optional_4_Byte_Slot;        // array of optional values seen
    private readonly SlotId _Evolving_FinalItemID_Slot;
    private readonly SlotId _Evolving_Current_Rank_Slot;
    private readonly SlotId _Evolving_Progress_Slot;
    private readonly SlotId _Evolving_Max_Rank_Slot;
    private readonly SlotId _Evolving_Timestamp_Slot;

    ///////////////////////////////////////////////////////////////////////////////////////////////
    // HandleInventory (constructor)
    //
    // Resolves the opcode and caches the field slots this handler reads.
    //
    // patchLevel:  The patch level this handler decodes against.
    ///////////////////////////////////////////////////////////////////////////////////////////////
    public HandleInventory(PatchLevel patchLevel)
        :base(patchLevel, "OP_Inventory")
    {
        _opcodeHandled = _registry.GetBaseOpcode(_patchLevel, _opcodeName);
        if (_opcodeHandled == PatchOpcode.None)
        {
            // happens when replaying captures before the opcode was added
            return;
        }

        _top_level_gate = _registry.GetOpcodeGateDefinition(_opcodeHandled);

        // handles of collections that we expect
        CollectionHandle itemCollection = _registry.GetCollectionHandle(_patchLevel, "Inventory Item");
        CollectionHandle evolvingCollection = _registry.GetCollectionHandle(_patchLevel, "Inventory_EvolvingItem");
        CollectionHandle augmentCollection = _registry.GetCollectionHandle(_patchLevel, "Inventory_AugmentFields");
        CollectionHandle effectsCollection = _registry.GetCollectionHandle(_patchLevel, "Item_Effects");
        CollectionHandle optional4sCollection = _registry.GetCollectionHandle(_patchLevel, "Inventory_Optional_4s");

        if (!itemCollection.Exists || !evolvingCollection.Exists || !augmentCollection.Exists || !optional4sCollection.Exists)
        {
            return;
        }
        _Item_Name_Slot = _registry.IndexOfField(itemCollection, "ItemName");
        _Item_Lore_Slot = _registry.IndexOfField(itemCollection, "ItemLore");

        _Item_String_Slot = _registry.IndexOfField(itemCollection, "IDString");

        _Current_Stack_Size_Slot = _registry.IndexOfField(itemCollection, "StackSize");
        _ContainerType_Slot = _registry.IndexOfField(itemCollection, "ContainerType");
        _Storage_Slot_Location_Slot = _registry.IndexOfField(itemCollection, "StorageSlot");
        _SubPosition_Slot = _registry.IndexOfField(itemCollection, "SubPosition");
        _AugPosition_Slot = _registry.IndexOfField(itemCollection, "AugPosition");
        _Field_7_Slot = _registry.IndexOfField(itemCollection, "Field7");
        _Field_8_Slot = _registry.IndexOfField(itemCollection, "Field8");
        _Field_9_Slot = _registry.IndexOfField(itemCollection, "Field9");
        _Field_10_Slot = _registry.IndexOfField(itemCollection, "Field10");
        _Field_11_Slot = _registry.IndexOfField(itemCollection, "Field11");
        _Remaining_Charges_Slot = _registry.IndexOfField(itemCollection, "Remaining_Charges");
        _IsAttuned_Slot = _registry.IndexOfField(itemCollection, "IsAttuned");
        _Field_14_Slot = _registry.IndexOfField(itemCollection, "Field14");
        _Field_15_Slot = _registry.IndexOfField(itemCollection, "Field15");
        _Field_16_Slot = _registry.IndexOfField(itemCollection, "Field16");
        _Field_17_Slot = _registry.IndexOfField(itemCollection, "Field17");
        _Is_Evolving_Slot = _registry.IndexOfField(itemCollection, "IsEvolving");
        _Field_19_Slot = _registry.IndexOfField(itemCollection, "Field19");
        _Field_20_Slot = _registry.IndexOfField(itemCollection, "Field20");
        _Field_21_Slot = _registry.IndexOfField(itemCollection, "Field21");
        _Field_22_Slot = _registry.IndexOfField(itemCollection, "Field22");
        _Field_23_Slot = _registry.IndexOfField(itemCollection, "Field23");
        _Field_24_Slot = _registry.IndexOfField(itemCollection, "Field24");
        _IsCopied_Slot = _registry.IndexOfField(itemCollection, "IsCopied");
        _Field_26_Slot = _registry.IndexOfField(itemCollection, "Field26");                         // 27
        _Field_27_Slot = _registry.IndexOfField(itemCollection, "Field27");                         // 28
        _Item_Type2_Slot = _registry.IndexOfField(itemCollection, "Item_Type_2");                   // 29
        _Item_Name_Slot = _registry.IndexOfField(itemCollection, "ItemName");                       // 30
        _Item_Lore_Slot = _registry.IndexOfField(itemCollection, "ItemLore");                       // 31
        _ITFile_Slot = _registry.IndexOfField(itemCollection, "IT File");                           // 32
        _DF_4_Slot = _registry.IndexOfField(itemCollection, "DF_4");                                // 33
        _Item_ID_Slot = _registry.IndexOfField(itemCollection, "Item_ID");                          // 34
        _Weight_Slot = _registry.IndexOfField(itemCollection, "Weight");                            // 35
        _DF_7_Slot = _registry.IndexOfField(itemCollection, "DF_7");                                // 37
        _Tradeable_Slot = _registry.IndexOfField(itemCollection, "Tradeable");                      // 37
        _Attuneable_Slot = _registry.IndexOfField(itemCollection, "Attuneable");                    // 38
        _Size_Slot = _registry.IndexOfField(itemCollection, "Item_Size");                           // 40
        _Usable_Slot_Mask = _registry.IndexOfField(itemCollection, "Usable_Slot_Mask");             // 41
        _Cost_Slot = _registry.IndexOfField(itemCollection, "Cost");
        _Icon_ID_Slot = _registry.IndexOfField(itemCollection, "Icon_ID");
        _DF_13_Slot = _registry.IndexOfField(itemCollection, "DF_13");
        _Is_Tradeskill_Slot = _registry.IndexOfField(itemCollection, "IsTradeskill");
        _Save_Cold_Slot = _registry.IndexOfField(itemCollection, "Save_Cold");                      // 46
        _Save_Disease_Slot = _registry.IndexOfField(itemCollection, "Save_Disease");                // 47
        _Save_Poison_Slot = _registry.IndexOfField(itemCollection, "Save_Poison");                  // 48
        _Save_Magic_Slot = _registry.IndexOfField(itemCollection, "Save_Magic");                    // 49
        _Save_Fire_Slot = _registry.IndexOfField(itemCollection, "Save_Fire");                      // 50
        _Save_Corruption_Slot = _registry.IndexOfField(itemCollection, "Save_Corruption");
        _Plus_Strength_Slot = _registry.IndexOfField(itemCollection, "Plus_Strength");              // 52
        _Plus_Stamina_Slot = _registry.IndexOfField(itemCollection, "Plus_Stamina");                // 53
        _Plus_Agility_Slot = _registry.IndexOfField(itemCollection, "Plus_Agility");                // 54
        _Plus_Dexterity_Slot = _registry.IndexOfField(itemCollection, "Plus_Dexterity");            // 55
        _Plus_Charisma_Slot = _registry.IndexOfField(itemCollection, "Plus_Charisma");              // 56
        _Plus_Intelligence_Slot = _registry.IndexOfField(itemCollection, "Plus_Intelligence");      // 57
        _Plus_Wisdom_Slot = _registry.IndexOfField(itemCollection, "Plus_Wisdom");                  // 58
        _Plus_HP_Slot = _registry.IndexOfField(itemCollection, "Plus_HP");                          // 59
                                                                                                    // No 60
        _Plus_Mana_Slot = _registry.IndexOfField(itemCollection, "Plus_Mana");                      // 61
        _Plus_Endurance_Slot = _registry.IndexOfField(itemCollection, "Plus_End");                  // 62
        _Plus_AC_Slot = _registry.IndexOfField(itemCollection, "Plus_AC");                          // 63
        _HP_Regen_Slot = _registry.IndexOfField(itemCollection, "HP_Regen");                        // 64
        _Mana_Regen_Slot = _registry.IndexOfField(itemCollection, "Mana_Regen");                    // 65
        _Unknown_66_Slot = _registry.IndexOfField(itemCollection, "Field_57C");                     // 66
        _Class_Mask_Slot = _registry.IndexOfField(itemCollection, "Class Mask");                    // 67
        _Race_Mask_Slot = _registry.IndexOfField(itemCollection, "Race Mask");                      // 68
        _Deity_Slot = _registry.IndexOfField(itemCollection, "Deity");                              // 69
        _Skill_Percent_Change_Slot = 
            _registry.IndexOfField(itemCollection, "Skill_Percent_Chance");                         // 70
        _Skill_Max_Change_Slot = _registry.IndexOfField(itemCollection, "Skill_Max_Change");        // 71
        _Skill_Slot = _registry.IndexOfField(itemCollection, "Skill_ID");                           // 72
        _Field_124_Slot = _registry.IndexOfField(itemCollection, "Field_124");                      // 73
        _Field_128_Slot = _registry.IndexOfField(itemCollection, "Field_128");                      // 74
        _Field_12C_Slot = _registry.IndexOfField(itemCollection, "Field_12C");                      // 75
        _Field_134_Slot = _registry.IndexOfField(itemCollection, "Field_134");                      // 76
        _Field_130_Slot = _registry.IndexOfField(itemCollection, "Field_130");                      // 77
        _Is_Magic_Slot = _registry.IndexOfField(itemCollection, "Is_Magic");                        // 78
        _Food_Drink_Value_Slot = _registry.IndexOfField(itemCollection, "FoodDrink_Value");         // 79
        _Required_Level_Slot = _registry.IndexOfField(itemCollection, "Required_Level");            // 80
        _Recommended_Level_Slot = _registry.IndexOfField(itemCollection, "Recommended_Level");      // 81
        _Bard_Value_Slot = _registry.IndexOfField(itemCollection, "Bard_Value");                    // 82
        _Field_13C_Slot = _registry.IndexOfField(itemCollection, "Field_13C");                      // 83
        _Light_Slot = _registry.IndexOfField(itemCollection, "Light");                              // 84
        _Weapon_Delay_Slot = _registry.IndexOfField(itemCollection, "Weapon_Delay");                // 85
        _Elemental_Dmg_Type_Slot =
            _registry.IndexOfField(itemCollection, "Elemental_Damage_Type");                        // 86
        _Elemental_Dmg_Amount_Slot =
            _registry.IndexOfField(itemCollection, "Elemental_Damage_Amount");                      // 87
        _Weapon_Range_Slot = _registry.IndexOfField(itemCollection, "Weapon_Range");                // 88
        _Base_Damage_Slot = _registry.IndexOfField(itemCollection, "Weapon_Base_Damage");           // 89
        _Color_Slot = _registry.IndexOfField(itemCollection, "Color");                              // 90
        _Prestige_Slot = _registry.IndexOfField(itemCollection, "Prestige");                        // 91
        _Item_Type1_Slot = _registry.IndexOfField(itemCollection, "Item_Type_1");                   // 92
        _Material_Slot = _registry.IndexOfField(itemCollection, "Material");                        // 93
        _Field_19C_Slot = _registry.IndexOfField(itemCollection, "Field_19C");                      // 94
        _Field_198_Slot = _registry.IndexOfField(itemCollection, "Field_198");                      // 95
        _Field_1A0_Slot = _registry.IndexOfField(itemCollection, "Field_1A0");                      // 96
        _Material2_Slot = _registry.IndexOfField(itemCollection, "Material2");                      // 97
        _Field_21C_Slot = _registry.IndexOfField(itemCollection, "Field_21C");                      // 98
        _Field_52C_Slot = _registry.IndexOfField(itemCollection, "Field_52C");                      // 99
        _Field_530_Slot = _registry.IndexOfField(itemCollection, "Field_530");                      // 100
        _CharmFileID_Slot = _registry.IndexOfField(itemCollection, "CharmFileID");                  // 101
        _CharmFileName_Slot = _registry.IndexOfField(itemCollection, "CharmFileName");              // 102
        _AugValue_Slot = _registry.IndexOfField(itemCollection, "AugValue");                        // 103
        _Field_1DC_Slot = _registry.IndexOfField(itemCollection, "Field_1DC");                      // 104
        _AugRestriction_Slot = _registry.IndexOfField(itemCollection, "AugRestriction");            // 105
                                                                                                    // 106 Augment Gate
        _LDON_Sold_Slot = _registry.IndexOfField(itemCollection, "LDON_Sold");                      // 107
        _LDON_Theme_Slot = _registry.IndexOfField(itemCollection, "LDON_Theme");                    // 108
        _LDON_Price_Slot = _registry.IndexOfField(itemCollection, "LDON_Price");                    // 109
        _Field_1F4_Slot = _registry.IndexOfField(itemCollection, "Field_1F4");                      // 110
        _Field_1F8_Slot = _registry.IndexOfField(itemCollection, "Field_1F8");                      // 111
        _Bag_Type_Slot = _registry.IndexOfField(itemCollection, "Bag_Type");                        // 112
        _Bag_Space_Slot = _registry.IndexOfField(itemCollection, "Bag_Space");                      // 113
        _Bag_Size_Slot = _registry.IndexOfField(itemCollection, "Bag_Size");                        // 114
        _Weight_Reduction_Slot = _registry.IndexOfField(itemCollection, "Weight_Reduction");        // 115
        _Field_540_Slot = _registry.IndexOfField(itemCollection, "Field_540");                      // 116
        _Field_541_Slot = _registry.IndexOfField(itemCollection, "Field_541");                      // 117
        _String_542_Slot = _registry.IndexOfField(itemCollection, "String_542");                    // 118
        _Lore_Group_Slot = _registry.IndexOfField(itemCollection, "Lore_Group");                    // 119
        _Field_F4_Slot = _registry.IndexOfField(itemCollection, "Field_F4");                        // 120
        _Tribute_Slot = _registry.IndexOfField(itemCollection, "Tribute");                          // 121
        _FV_Nodrop_Slot = _registry.IndexOfField(itemCollection, "FV_Nodrop");                      // 122
        _Plus_Attack_Slot = _registry.IndexOfField(itemCollection, "Plus_Attack");                  // 123
        _Haste_Slot = _registry.IndexOfField(itemCollection, "Haste");                              // 124
        _Field_564_Slot = _registry.IndexOfField(itemCollection, "Field_564");                      // 125
        _Aug_Distiller_Needed = _registry.IndexOfField(itemCollection, "Aug_Distiller_Needed");     // 126
        _Field_584_Slot = _registry.IndexOfField(itemCollection, "Field_584");                      // 127
        _Field_588_Slot = _registry.IndexOfField(itemCollection, "Field_588");                      // 128
        _Field_58C_Slot = _registry.IndexOfField(itemCollection, "Field_58C");                      // 129
        _Field_58D_Slot = _registry.IndexOfField(itemCollection, "Field_58D");                      // 130
        _Max_Stack_Size_Slot = _registry.IndexOfField(itemCollection, "Max_Stack_Size");            // 131
        _Field_594_Slot = _registry.IndexOfField(itemCollection, "Field_594");                      // 132
        _Field_5A9_Slot = _registry.IndexOfField(itemCollection, "Field_5A9");                      // 133
        _Blob_4DC_Slot = _registry.IndexOfField(itemCollection, "Blob_4DC");                        // 134
                                                                                                    // 135 Effects Gate
        _Field_5A0_Slot = _registry.IndexOfField(itemCollection, "Field_5A0");                      // 136
        _Field_5A8_Slot = _registry.IndexOfField(itemCollection, "Field_5A8");                      // 137
        _Field_598_Slot = _registry.IndexOfField(itemCollection, "Field_598");                      // 138
        _Purity_Slot = _registry.IndexOfField(itemCollection, "Purity");                            // 139
        _Backstab_Damage_Slot = _registry.IndexOfField(itemCollection, "Backstab_Damage");          // 140
        _Heroic_Strength_Slot = _registry.IndexOfField(itemCollection, "Heroic_Strength");          // 141
        _Heroic_Intelligence_Slot = _registry.IndexOfField(itemCollection, "Heroic_Intelligence");  // 142
        _Heroic_Wisdom_Slot = _registry.IndexOfField(itemCollection, "Heroic_Wisdom");              // 143
        _Heroic_Agility_Slot = _registry.IndexOfField(itemCollection, "Heroic_Agility");            // 144
        _Heroic_Dexterity_Slot = _registry.IndexOfField(itemCollection, "Heroic_Dexterity");        // 145
        _Heroic_Stamina_Slot = _registry.IndexOfField(itemCollection, "Heroic_Stamina");            // 146
        _Heroic_Charisma_Slot = _registry.IndexOfField(itemCollection, "Heroic_Charisma");          // 147
        _Heal_Amount_Slot = _registry.IndexOfField(itemCollection, "Heal_Amount");                  // 148
        _Spell_Damage_Slot = _registry.IndexOfField(itemCollection, "Spell_Damage");                // 149
        _Clairvoyance = _registry.IndexOfField(itemCollection, "Clairvoyance");                     // 150
        _Field_5b0_Slot = _registry.IndexOfField(itemCollection, "Field_5b0");                      // 151
        _Field_5b4_Slot = _registry.IndexOfField(itemCollection, "Field_5b4");                      // 152
        _Field_5A4_Slot = _registry.IndexOfField(itemCollection, "Field_5A4");                      // 153
        _Field_D3_Slot = _registry.IndexOfField(itemCollection, "Field_D3");                        // 154
        _Placeable2 = _registry.IndexOfField(itemCollection, "Placeable2");                         // 155
        _Field_5bC_Slot = _registry.IndexOfField(itemCollection, "Field_5bC");                      // 156
        _Field_5C0_Slot = _registry.IndexOfField(itemCollection, "Field_5C0");                      // 157
        _Field_5C4_Slot = _registry.IndexOfField(itemCollection, "Field_5C4");                      // 158
        _Field_5C8_Slot = _registry.IndexOfField(itemCollection, "Field_5C8");                      // 159
        _Field_5CC_Slot = _registry.IndexOfField(itemCollection, "Field_5CC");                      // 160
        _Field_5D0_Slot = _registry.IndexOfField(itemCollection, "Field_5D0");                      // 161
        _Field_5D4_Slot = _registry.IndexOfField(itemCollection, "Field_5D4");                      // 162
        _String_5D8_Slot = _registry.IndexOfField(itemCollection, "String_5D8");                    // 163
        _Field_614_Slot = _registry.IndexOfField(itemCollection, "Field_614");                      // 164
        _Field_5F8_Slot = _registry.IndexOfField(itemCollection, "Field_5F8");                      // 165
        _Field_5FC_Slot = _registry.IndexOfField(itemCollection, "Field_5FC");                      // 166
        _Field_5FD_Slot = _registry.IndexOfField(itemCollection, "Field_5FD");                      // 167
        _Field_600_Slot = _registry.IndexOfField(itemCollection, "Field_600");                      // 168
        _Field_604_Slot = _registry.IndexOfField(itemCollection, "Field_604");                      // 169
        _Field_608_Slot = _registry.IndexOfField(itemCollection, "Field_608");                      // 170
        _Field_60C_Slot = _registry.IndexOfField(itemCollection, "Field_60C");                      // 171
        _Field_610_Slot = _registry.IndexOfField(itemCollection, "Field_610");                      // 172
        _Field_65C_Slot = _registry.IndexOfField(itemCollection, "Field_65C");                      // 173
                                                                                                    // 174 Optional 4s Gate
        _Field_D4_Slot = _registry.IndexOfField(itemCollection, "Field_D4");                        // 175
        _Field_D5_Slot = _registry.IndexOfField(itemCollection, "Field_D5");                        // 176
        _Field_D6_Slot = _registry.IndexOfField(itemCollection, "Field_D6");                        // 177
        _Field_D7_Slot = _registry.IndexOfField(itemCollection, "Field_D7");                        // 178
        _Field_D8_Slot = _registry.IndexOfField(itemCollection, "Field_D8");                        // 179
        _Field_DC_Slot = _registry.IndexOfField(itemCollection, "Field_DC");                        // 180
        _Field_DD_Slot = _registry.IndexOfField(itemCollection, "Field_DD");                        // 181
        _Field_DE_Slot = _registry.IndexOfField(itemCollection, "Field_DE");                        // 182
        _Field_DF_Slot = _registry.IndexOfField(itemCollection, "Field_DF");                        // 183
        _Field_E0_Slot = _registry.IndexOfField(itemCollection, "Field_E0");                        // 184
        _Field_E4_Slot = _registry.IndexOfField(itemCollection, "Field_E4");                        // 185
        _Field_184_Slot = _registry.IndexOfField(itemCollection, "Field_184");                      // 186
        _Field_188_Slot = _registry.IndexOfField(itemCollection, "Field_188");                      // 187
        _Field_F0_Slot = _registry.IndexOfField(itemCollection, "Field_F0");                        // 188
        _Field_F5_Slot = _registry.IndexOfField(itemCollection, "Field_F5");                        // 189
        _Field_618_Slot = _registry.IndexOfField(itemCollection, "Field_618");                      // 190
        _String_61C_Slot = _registry.IndexOfField(itemCollection, "String_61C");                    // 191
        _Child_Count_Slot = _registry.IndexOfField(itemCollection, "ChildCount");                   // 192
                                                                                                    // 193 None
                                                                                                    // 194 ChildItems Gate
                                                                                                    // 195 None
        _Field_2C_Slot = _registry.IndexOfField(itemCollection, "Field_2C");                        // 196
                                                                                                    // 197 None
        _Field_30_Slot = _registry.IndexOfField(itemCollection, "Field_30");                        // 198
        _Field_48_Slot = _registry.IndexOfField(itemCollection, "Field_48");                        // 199

        _Augment_Type_Slot = _registry.IndexOfField(augmentCollection, "Augment_Type");
        _Augment_Visible_Slot = _registry.IndexOfField(augmentCollection, "Augment_Visible");
        _Augment_Unknown_Slot = _registry.IndexOfField(augmentCollection, "Augment_Unknown");

        _Effect_SpellId_Slot = _registry.IndexOfField(effectsCollection, "Effect_Spell_ID");
        _Effect_Level2_Slot = _registry.IndexOfField(effectsCollection, "Effect_Level2");
        _Effect_Type_Slot = _registry.IndexOfField(effectsCollection, "Effect_Type");
        _Effect_Level_Slot = _registry.IndexOfField(effectsCollection, "Effect_Level");
        _Effect_Max_Charges_Slot = _registry.IndexOfField(effectsCollection, "Effect_Max_Charges");
        _Effect_Casttime_Slot = _registry.IndexOfField(effectsCollection, "Effect_Casttime");
        _Effect_Recasttime_Slot = _registry.IndexOfField(effectsCollection, "Effect_Recasttime");
        _Effect_Recasttype_Slot = _registry.IndexOfField(effectsCollection, "Effect_Recasttype");
        _Effect_Recastdelay_Slot = _registry.IndexOfField(effectsCollection, "Effect_Recastdelay");
        _Effect_Name_Slot = _registry.IndexOfField(effectsCollection, "Effect_Name");
        _Effect_Unknown7_Slot = _registry.IndexOfField(effectsCollection, "Unknown_280");

        _Field_Optional_4_Byte_Slot = _registry.IndexOfField(optional4sCollection, "Unknown_Optional_Int");
        _Evolving_FinalItemID_Slot = _registry.IndexOfField(evolvingCollection, "Field1");
        _Evolving_Current_Rank_Slot = _registry.IndexOfField(evolvingCollection, "Field2");
        _Evolving_Progress_Slot = _registry.IndexOfField(evolvingCollection, "Field3");
        _Evolving_Max_Rank_Slot = _registry.IndexOfField(evolvingCollection, "Field4");
        _Evolving_Timestamp_Slot = _registry.IndexOfField(evolvingCollection, "Field5");
    }

    ///////////////////////////////////////////////////////////////////////////////////////////////
    // HandlePacket
    //
    // Dispatches to direction-specific handlers.
    //
    // data:       The application payload
    // metadata:  Packet metadata (timestamp, source/dest)
    ///////////////////////////////////////////////////////////////////////////////////////////////
    public override void HandlePacket(ReadOnlySpan<byte> data, PacketMetadata metadata)
    {
        switch (metadata.Channel)
        {
            case SoeConstants.StreamId.StreamZoneToClient:
                HandleZoneToClient(data, metadata);
                break;
        }
    }

    ///////////////////////////////////////////////////////////////////////////////////////////////
    // HandleZoneToClient
    //
    // Extracts an inventory packet and stores the worn items it carries into
    // the owning character.
    //
    // data:      The application payload
    // metadata:  Packet metadata (timestamp, source/dest)
    ///////////////////////////////////////////////////////////////////////////////////////////////
    public void HandleZoneToClient(ReadOnlySpan<byte> data, PacketMetadata metadata)
    {
        // My best guess as to when a session is usable
        metadata.Session.MarkEstablished();

        try
        {
            GateHandle rootGate = _extractor.Extract(_top_level_gate, data);
            if (rootGate.Exists == false)
            {
                DebugLog.Write(LogChannel.Opcodes, "Inventory: no root gate, nothing stored",
                    LogLevel.Warn);
                return;
            }

            CaptureInventory(metadata, data);
        }
        finally
        {
            _extractor.Release();
        }
    }

    ///////////////////////////////////////////////////////////////////////////////////////////////
    // CaptureInventory
    //
    // Stores every item from an extracted inventory packet into the owning
    // character.  The character's items are cleared first because the packet is
    // a complete snapshot.  Walks the top-level Item List gate and captures each
    // item together with its contents and augments.  Must be called with the
    // extraction active and the root gate's bag current.
    //
    // metadata:  Packet metadata, used to resolve the owning character.
    // data:      The application payload.
    ///////////////////////////////////////////////////////////////////////////////////////////////
    private void CaptureInventory(PacketMetadata metadata, ReadOnlySpan<byte> data)
    {
        if (metadata.Character == null)
        {
            DebugLog.Write(LogChannel.Inventory, "CaptureInventory: no Character for inventory", LogLevel.Warn);
            return;
        }

        SlotId itemListSlot = _registry.IndexOfField(_extractor.CollectionOf(), "Item List");
        GateHandle itemListGate = _extractor.GetGateAt(itemListSlot);
        if (itemListGate.Exists == false)
        {
            DebugLog.Write(LogChannel.Inventory, "CaptureInventory: no Item List gate; items not stored for '" +
                metadata.CharacterName + "'", LogLevel.Warn);
            return;
        }

        metadata.Character.ClearItems();

        uint itemCount = _extractor.BagCount(itemListGate);
        uint storedCount = 0;

        DebugLog.Write(LogChannel.Inventory, "CaptureInventory: " + itemCount + " top-level items for '" +
            metadata.CharacterName + "'", LogLevel.Info);

        for (uint itemIndex = 0; itemIndex < itemCount; itemIndex++)
        {
            storedCount += CaptureItem(itemListGate, itemIndex, metadata.Character, null, data);
        }

        ItemInstanceGateway.Instance.StoreSnapshot(metadata.Character);
        metadata.Character.RecalculateWornBonuses();
        StatBonuses wornBonuses = metadata.Character.WornBonuses;
        DebugLog.Write(LogChannel.Inventory, "CaptureInventory: '" + metadata.CharacterName + "' worn HP bonus " +
            wornBonuses.HP + ", heroic stamina " + wornBonuses.HeroicStamina, LogLevel.Info);


        DebugLog.Write(LogChannel.Inventory, "CaptureInventory: stored " + storedCount + " items, including contents " +
            "and augments, for '" + metadata.CharacterName + "'", LogLevel.Trace);
    }

    ///////////////////////////////////////////////////////////////////////////////////////////////
    // CaptureItem
    //
    // Stores the item in the given gate's instance at itemIndex into the character,
    // then descends into that item's ChildItems and stores each child the same way,
    // with this item as its parent.  The item's position, id, stack size, and
    // remaining charges are read from its own serialization header.  When the
    // character rejects the item, its children are not stored.
    //
    // itemGate:   The gate whose instance holds this item.
    // itemIndex:  The instance index of this item within itemGate.
    // character:  The character receiving the item.
    // parent:     The instance holding this item, or null for a top-level item.
    // data:       The application payload.
    //
    // Returns:  The number of items stored: this item plus all stored descendants.
    ///////////////////////////////////////////////////////////////////////////////////////////////
    private uint CaptureItem(GateHandle itemGate, uint itemIndex, Character character, ItemInstance? parent, ReadOnlySpan<byte> data)
    {
        _extractor.EnterGate(itemGate, itemIndex);

        StorageSystem storage = (StorageSystem)_extractor.GetUIntAt(_ContainerType_Slot);
        uint mainPosition = _extractor.GetUIntAt(_Storage_Slot_Location_Slot);
        uint subPosition = _extractor.GetUIntAt(_SubPosition_Slot);
        uint augPosition = _extractor.GetUIntAt(_AugPosition_Slot);

        ItemInstance instance = new ItemInstance();
        instance.Location = new ItemLocation(storage, mainPosition, subPosition, augPosition);
        instance.Id = (ItemId)_extractor.GetUIntAt(_Item_ID_Slot);
        instance.StackSize = _extractor.GetUIntAt(_Current_Stack_Size_Slot);
        instance.RemainingCharges = _extractor.GetUIntAt(_Remaining_Charges_Slot);
        instance.IsAttuned = _extractor.GetUIntAt(_IsAttuned_Slot) != 0u;
        instance.IsCopied = _extractor.GetUIntAt(_IsCopied_Slot) != 0u;

        if (ItemRepository.Instance.Contains(instance.Id) == false)
        {
            ItemRecord record = BuildItemRecord(data);
            BuildItemEffects(itemGate, itemIndex, record, data);
            BuildItemAugmentationSlots(itemGate, itemIndex, record);
            ItemRepository.Instance.Add(record);
        }
        else
        {
            DebugLog.Write(LogChannel.Inventory, "CaptureItem: item " + instance.Id +
                " already defined; record not built", LogLevel.Trace);
        }

        if (character.AddItem(instance, parent) == false)
        {
            DebugLog.Write(LogChannel.Inventory, "CaptureItem: item " + instance.Id + " at " + instance.Location +
                " rejected for '" + character.Name + "'; its children are not stored", LogLevel.Warn);
            return 0;
        }
        string itemName = _extractor.GetStringAt(_Item_Name_Slot, data);
        DebugLog.Write(LogChannel.Inventory, "CaptureItem: stored item " + itemName + " (" + instance.Id + ")" + " at " + instance.Location +
            " for '" + character.Name + "', stack " + instance.StackSize + ", charges " +
            instance.RemainingCharges, LogLevel.Trace);

        uint storedCount = 1;

        SlotId childItemsSlot = _registry.IndexOfField(_extractor.CollectionOf(), "ChildItems");
        if (_extractor.IsPresent(childItemsSlot) == false)
        {
            DebugLog.Write(LogChannel.Inventory, "CaptureItem: item " + instance.Id + " at " + instance.Location +
                " has no ChildItems", LogLevel.Trace);
            return storedCount;
        }

        GateHandle childItemsGate = _extractor.GetGateAt(childItemsSlot);
        if (childItemsGate.Exists == false)
        {
            DebugLog.Write(LogChannel.Inventory, "CaptureItem: item " + instance.Id + " at " + instance.Location +
                " ChildItems slot present but no gate", LogLevel.Warn);
            return storedCount;
        }

        uint childCount = _extractor.BagCount(childItemsGate);
        DebugLog.Write(LogChannel.Inventory, "CaptureItem: item " + itemName + " (" + instance.Id + ") at " + instance.Location +
            " has " + childCount + " child entries", LogLevel.Trace);

        for (uint childEntry = 0; childEntry < childCount; childEntry++)
        {
            _extractor.EnterGate(childItemsGate, childEntry);

            SlotId childIndexSlot = _registry.IndexOfField(_extractor.CollectionOf(), "Child Index");
            uint childIndex = _extractor.GetUIntAt(childIndexSlot);

            SlotId childItemSlot = _registry.IndexOfField(_extractor.CollectionOf(), "Child Item");
            if (_extractor.IsPresent(childItemSlot) == false)
            {
                DebugLog.Write(LogChannel.Inventory, "CaptureItem: child slot " + childIndex + " of item " +
                    instance.Id + " is empty", LogLevel.Trace);
                continue;
            }

            GateHandle singleItemGate = _extractor.GetGateAt(childItemSlot);
            if (singleItemGate.Exists == false)
            {
                DebugLog.Write(LogChannel.Inventory, "CaptureItem: child slot " + childIndex + " of item " +
                    instance.Id + " present but no gate", LogLevel.Warn);
                continue;
            }

            storedCount += CaptureItem(singleItemGate, 0u, character, instance, data);
        }

        return storedCount;
    }

    ///////////////////////////////////////////////////////////////////////////////////////////////
    // BuildItemRecord
    //
    // Builds an ItemRecord from the item in the extractor's active bag.  Reads every
    // definition field in wire order into a new record.  The effects list and the
    // are left at their defaults.
    //
    // data:     The application payload.
    //
    // Returns:  The filled record.
    ///////////////////////////////////////////////////////////////////////////////////////////////
    private ItemRecord BuildItemRecord(ReadOnlySpan<byte> data)
    {
        ItemRecord record = new ItemRecord();

        record.IdString = _extractor.GetStringAt(_Item_String_Slot, data);                            // 1
        record.Unknown_7 = _extractor.GetUInt64At(_Field_7_Slot);                               // 7
        record.Unknown_8 = _extractor.GetUIntAt(_Field_8_Slot);                                 // 8
        record.Unknown_9 = _extractor.GetUIntAt(_Field_9_Slot);                                 // 9
        record.Unknown_10 = _extractor.GetUInt64At(_Field_10_Slot);                             // 10
        record.Unknown_11 = _extractor.GetUIntAt(_Field_11_Slot);                               // 11
        record.Unknown_14 = _extractor.GetUIntAt(_Field_14_Slot);                               // 14
        record.Unknown_15 = _extractor.GetUIntAt(_Field_15_Slot);                               // 15
        record.Unknown_16 = (byte)_extractor.GetUIntAt(_Field_16_Slot);                         // 16
        record.Unknown_17 = _extractor.GetUIntAt(_Field_17_Slot);                               // 17
        record.Is_Evolving_Item = _extractor.GetUIntAt(_Is_Evolving_Slot) != 0u;                // 18
        record.Unknown_20 = _extractor.GetUIntAt(_Field_19_Slot);                               // 20
        record.Unknown_21 = _extractor.GetUIntAt(_Field_20_Slot);                               // 21
        record.Unknown_22 = _extractor.GetUIntAt(_Field_21_Slot);                               // 22
        record.Unknown_23 = _extractor.GetUIntAt(_Field_22_Slot);                               // 23
        record.Unknown_24 = _extractor.GetUIntAt(_Field_23_Slot);                               // 24
        record.Unknown_25 = _extractor.GetUIntAt(_Field_24_Slot);                               // 25
        record.Unknown_27 = _extractor.GetUIntAt(_Field_26_Slot);                               // 27
        record.Unknown_28 = _extractor.GetUIntAt(_Field_27_Slot);                               // 28
        record.ItemType2 = (byte)_extractor.GetUIntAt(_Item_Type2_Slot);                        // 29
        record.Name = _extractor.GetStringAt(_Item_Name_Slot, data);                            // 30
        record.Lore = _extractor.GetStringAt(_Item_Lore_Slot, data);                            // 31
        record.IT_File = _extractor.GetUIntAt(_ITFile_Slot);                                    // 32
        record.Unknown_33 = _extractor.GetUIntAt(_DF_4_Slot);                                   // 33
        record.Id = (ItemId)_extractor.GetUIntAt(_Item_ID_Slot);                                // 34
        record.Weight = _extractor.GetFloatAt(_Weight_Slot);                                    // 35
        record.Unknown_36 = (byte)_extractor.GetUIntAt(_DF_7_Slot);                             // 36
        record.Tradeable = (byte)_extractor.GetUIntAt(_Tradeable_Slot);                         // 37
        record.Attuneable = (byte)_extractor.GetUIntAt(_Attuneable_Slot);                       // 38
        record.Size = (byte)_extractor.GetUIntAt(_Size_Slot);                                   // 40
        record.UsableSlotMask = _extractor.GetUIntAt(_Usable_Slot_Mask);                        // 41
        record.Cost = _extractor.GetUIntAt(_Cost_Slot);                                         // 42
        record.Icon_ID = _extractor.GetUIntAt(_Icon_ID_Slot);                                   // 43
        record.Unknown_44 = (byte)_extractor.GetUIntAt(_DF_13_Slot);                            // 44
        record.IsTradeskill = _extractor.GetUIntAt(_Is_Tradeskill_Slot) != 0u;                  // 45
        record.SaveCold = (byte)_extractor.GetIntAt(_Save_Cold_Slot);                          // 46
        record.SaveDisease = (byte)_extractor.GetIntAt(_Save_Disease_Slot);                    // 47
        record.SavePoison = (byte)_extractor.GetIntAt(_Save_Poison_Slot);                      // 48
        record.SaveMagic = (byte)_extractor.GetIntAt(_Save_Magic_Slot);                        // 49
        record.SaveFire = (byte)_extractor.GetIntAt(_Save_Fire_Slot);                          // 50
        record.SaveCorruption = (byte)_extractor.GetUIntAt(_Save_Corruption_Slot);              // 51
        record.PlusStrength = (sbyte)_extractor.GetIntAt(_Plus_Strength_Slot);                  // 52
        record.PlusStamina = (sbyte)_extractor.GetIntAt(_Plus_Stamina_Slot);                    // 53
        record.PlusAgility = (sbyte)_extractor.GetIntAt(_Plus_Agility_Slot);                    // 54
        record.PlusDexterity = (sbyte)_extractor.GetIntAt(_Plus_Dexterity_Slot);                // 55
        record.PlusCharisma = (sbyte)_extractor.GetIntAt(_Plus_Charisma_Slot);                  // 56
        record.PlusIntelligence = (sbyte)_extractor.GetIntAt(_Plus_Intelligence_Slot);          // 57
        record.PlusWisdom = (sbyte)_extractor.GetIntAt(_Plus_Wisdom_Slot);                      // 58
        record.PlusHP = _extractor.GetIntAt(_Plus_HP_Slot);                                     // 59
        record.PlusMana = _extractor.GetIntAt(_Plus_Mana_Slot);                                 // 61
        record.PlusEndurance = _extractor.GetIntAt(_Plus_Endurance_Slot);                       // 62
        record.PlusAC = _extractor.GetIntAt(_Plus_AC_Slot);                                     // 63
        record.HpRegen = _extractor.GetIntAt(_HP_Regen_Slot);                                   // 64
        record.ManaRegen = _extractor.GetIntAt(_Mana_Regen_Slot);                               // 65
        record.Unknown_66 = _extractor.GetUIntAt(_Unknown_66_Slot);                             // 66
        record.ClassMask = _extractor.GetUIntAt(_Class_Mask_Slot);                              // 67
        record.RaceMask = _extractor.GetUIntAt(_Race_Mask_Slot);                                // 68
        record.Deity = _extractor.GetUIntAt(_Deity_Slot);                                       // 69
        record.Skill_Percent_Chance = _extractor.GetUIntAt(_Skill_Percent_Change_Slot);         // 70
        record.Skill_Max_Change = _extractor.GetUIntAt(_Skill_Max_Change_Slot);                 // 71
        record.Skill_ID = (EQSkill)_extractor.GetUIntAt(_Skill_Slot);                           // 72                         // 72                                  // 72
        record.Unknown_73 = _extractor.GetUIntAt(_Field_124_Slot);                              // 73
        record.Unknown_74 = _extractor.GetUIntAt(_Field_128_Slot);                              // 74
        record.Unknown_75 = _extractor.GetUIntAt(_Field_12C_Slot);                              // 75
        record.Unknown_76 = _extractor.GetUIntAt(_Field_134_Slot);                              // 76
        record.Unknown_77 = _extractor.GetUIntAt(_Field_130_Slot);                              // 77
        record.Is_Magic = (byte)_extractor.GetUIntAt(_Is_Magic_Slot);                           // 78
        record.FoodDrinkValue = _extractor.GetUIntAt(_Food_Drink_Value_Slot);                   // 79
        record.RequiredLevel = _extractor.GetUIntAt(_Required_Level_Slot);                      // 80
        record.RecommendedLevel = _extractor.GetUIntAt(_Recommended_Level_Slot);                // 81
        record.Bard_Value = _extractor.GetUIntAt(_Bard_Value_Slot);                             // 82
        record.Unknown_83 = _extractor.GetUIntAt(_Field_13C_Slot);                              // 83
        record.Light = (byte)_extractor.GetUIntAt(_Light_Slot);                                 // 84
        record.Weapon_Delay = (byte)_extractor.GetUIntAt(_Weapon_Delay_Slot);                   // 85
        record.Elemental_Damage_Type = (byte)_extractor.GetUIntAt(_Elemental_Dmg_Type_Slot);       // 86
        record.Elemental_Damage_Amount = (byte)_extractor.GetUIntAt(_Elemental_Dmg_Amount_Slot);   // 87
        record.Weapon_Range = (byte)_extractor.GetUIntAt(_Weapon_Range_Slot);                   // 88
        record.Weapon_Base_Damage = _extractor.GetUIntAt(_Base_Damage_Slot);                    // 89
        record.Color = _extractor.GetUIntAt(_Color_Slot);                                       // 90
        record.Prestige = _extractor.GetUIntAt(_Prestige_Slot);                                 // 91
        record.ItemType1 = (byte)_extractor.GetUIntAt(_Item_Type1_Slot);                        // 92
        record.Material = _extractor.GetUIntAt(_Material_Slot);                                 // 93
        record.Unknown_94 = _extractor.GetUIntAt(_Field_19C_Slot);                              // 94
        record.Unknown_95 = _extractor.GetUIntAt(_Field_198_Slot);                              // 95
        record.Unknown_96 = _extractor.GetUIntAt(_Field_1A0_Slot);                              // 96
        record.Material2 = _extractor.GetUIntAt(_Material2_Slot);                               // 97
        record.Unknown_98 = _extractor.GetFloatAt(_Field_21C_Slot);                             // 98
        record.Unknown_99 = _extractor.GetUIntAt(_Field_52C_Slot);                              // 99
        record.Unknown_100 = _extractor.GetUIntAt(_Field_530_Slot);                             // 100
        record.CharmFileID = _extractor.GetUIntAt(_CharmFileID_Slot);                           // 101
        record.CharmFileName = _extractor.GetStringAt(_CharmFileName_Slot, data);                     // 102
        record.AugValue = _extractor.GetUIntAt(_AugValue_Slot);                                 // 103
        record.Unknown_104 = _extractor.GetUIntAt(_Field_1DC_Slot);                             // 104
        record.AugRestriction = _extractor.GetUIntAt(_AugRestriction_Slot);                     // 105
        record.LDON_Sold = _extractor.GetUIntAt(_LDON_Sold_Slot);                               // 107
        record.LDON_Theme = _extractor.GetUIntAt(_LDON_Theme_Slot);                             // 108
        record.LDON_Price = _extractor.GetUIntAt(_LDON_Price_Slot);                             // 109
        record.Unknown_110 = _extractor.GetUIntAt(_Field_1F4_Slot);                             // 110
        record.Unknown_111 = _extractor.GetUIntAt(_Field_1F8_Slot);                             // 111
        record.Bag_Type = (byte)_extractor.GetUIntAt(_Bag_Type_Slot);                           // 112
        record.Bag_Slot_Count = (byte)_extractor.GetUIntAt(_Bag_Space_Slot);                    // 113
        record.Bag_Size = (byte)_extractor.GetUIntAt(_Bag_Size_Slot);                           // 114
        record.Bag_Weight_Reduction = (byte)_extractor.GetUIntAt(_Weight_Reduction_Slot);       // 115
        record.Unknown_116 = (byte)_extractor.GetUIntAt(_Field_540_Slot);                       // 116
        record.Unknown_117 = (byte)_extractor.GetUIntAt(_Field_541_Slot);                       // 117
        record.Unknown_118 = _extractor.GetStringAt(_String_542_Slot, data);                          // 118
        record.LoreGroup = _extractor.GetUIntAt(_Lore_Group_Slot);                              // 119
        record.Unknown_120 = (byte)_extractor.GetUIntAt(_Field_F4_Slot);                        // 120
        record.Tribute = _extractor.GetUIntAt(_Tribute_Slot);                                   // 121
        record.FV_Nodrop = _extractor.GetUIntAt(_FV_Nodrop_Slot);                               // 122
        record.PlusAttack = _extractor.GetIntAt(_Plus_Attack_Slot);                             // 123
        record.Haste = _extractor.GetUIntAt(_Haste_Slot);                                       // 124
        record.Unknown_125 = _extractor.GetUIntAt(_Field_564_Slot);                             // 125
        record.AugDistillerNeeded = _extractor.GetUIntAt(_Aug_Distiller_Needed);                // 126
        record.Unknown_127 = _extractor.GetUIntAt(_Field_584_Slot);                             // 127
        record.Unknown_128 = _extractor.GetUIntAt(_Field_588_Slot);                             // 128
        record.Unknown_129 = (byte)_extractor.GetUIntAt(_Field_58C_Slot);                       // 129
        record.Unknown_130 = (byte)_extractor.GetUIntAt(_Field_58D_Slot);                       // 130
        record.Max_Stack_Size = _extractor.GetUIntAt(_Max_Stack_Size_Slot);                     // 131
        record.Unknown_132 = (byte)_extractor.GetUIntAt(_Field_594_Slot);                       // 132
        record.Unknown_133 = (byte)_extractor.GetUIntAt(_Field_5A9_Slot);                       // 133
        record.Unknown_134 = _extractor.GetBlobAt(_Blob_4DC_Slot).ToArray();                    // 134
        record.Unknown_136 = _extractor.GetUIntAt(_Field_5A0_Slot);                             // 136
        record.Unknown_137 = (byte)_extractor.GetUIntAt(_Field_5A8_Slot);                       // 137
        record.Unknown_138 = _extractor.GetUIntAt(_Field_598_Slot);                             // 138
        record.Purity = _extractor.GetUIntAt(_Purity_Slot);                                     // 139
        record.Backstab_Damage = _extractor.GetUIntAt(_Backstab_Damage_Slot);                   // 140
        record.Heroic_Strength = _extractor.GetUIntAt(_Heroic_Strength_Slot);                   // 141
        record.Heroic_Intelligence = _extractor.GetUIntAt(_Heroic_Intelligence_Slot);           // 142
        record.Heroic_Wisdom = _extractor.GetUIntAt(_Heroic_Wisdom_Slot);                       // 143
        record.Heroic_Agility = _extractor.GetUIntAt(_Heroic_Agility_Slot);                     // 144
        record.Heroic_Dexterity = _extractor.GetUIntAt(_Heroic_Dexterity_Slot);                 // 145
        record.Heroic_Stamina = _extractor.GetUIntAt(_Heroic_Stamina_Slot);                     // 146
        record.Heroic_Charisma = _extractor.GetUIntAt(_Heroic_Charisma_Slot);                   // 147
        record.Heal_Amount = _extractor.GetUIntAt(_Heal_Amount_Slot);                           // 148
        record.Spell_Damage = _extractor.GetUIntAt(_Spell_Damage_Slot);                         // 149
        record.Clairvoyance = _extractor.GetUIntAt(_Clairvoyance);                              // 150
        record.Unknown_151 = _extractor.GetUIntAt(_Field_5b0_Slot);                             // 151
        record.Unknown_152 = (byte)_extractor.GetUIntAt(_Field_5b4_Slot);                       // 152
        record.Unknown_153 = _extractor.GetUIntAt(_Field_5A4_Slot);                             // 153
        record.Unknown_154 = (byte)_extractor.GetUIntAt(_Field_D3_Slot);                        // 154
        record.Placeable2 = _extractor.GetUIntAt(_Placeable2);                                  // 155
        record.Unknown_156 = (byte)_extractor.GetUIntAt(_Field_5bC_Slot);                       // 156
        record.Unknown_157 = _extractor.GetUIntAt(_Field_5C0_Slot);                             // 157
        record.Unknown_158 = _extractor.GetUIntAt(_Field_5C4_Slot);                             // 158
        record.Unknown_159 = _extractor.GetFloatAt(_Field_5C8_Slot);                            // 159
        record.Unknown_160 = _extractor.GetFloatAt(_Field_5CC_Slot);                            // 160
        record.Unknown_161 = _extractor.GetUIntAt(_Field_5D0_Slot);                             // 161
        record.Unknown_162 = _extractor.GetUIntAt(_Field_5D4_Slot);                             // 162
        record.Unknown_163 = _extractor.GetStringAt(_String_5D8_Slot, data);                          // 163
        record.Unknown_164 = (byte)_extractor.GetUIntAt(_Field_614_Slot);                       // 164
        record.Unknown_165 = _extractor.GetUIntAt(_Field_5F8_Slot);                             // 165
        record.Unknown_166 = (byte)_extractor.GetUIntAt(_Field_5FC_Slot);                       // 166
        record.Unknown_167 = (byte)_extractor.GetUIntAt(_Field_5FD_Slot);                       // 167
        record.Unknown_168 = _extractor.GetUIntAt(_Field_600_Slot);                             // 168
        record.Unknown_169 = _extractor.GetFloatAt(_Field_604_Slot);                            // 169
        record.Unknown_170 = _extractor.GetUIntAt(_Field_608_Slot);                             // 170
        record.Unknown_171 = _extractor.GetUIntAt(_Field_60C_Slot);                             // 171
        record.Unknown_172 = _extractor.GetUIntAt(_Field_610_Slot);                             // 172
        record.Unknown_173 = (byte)_extractor.GetUIntAt(_Field_65C_Slot);                       // 173
        record.Unknown_175 = (byte)_extractor.GetUIntAt(_Field_D4_Slot);                        // 175
        record.Unknown_176 = (byte)_extractor.GetUIntAt(_Field_D5_Slot);                        // 176
        record.Unknown_177 = (byte)_extractor.GetUIntAt(_Field_D6_Slot);                        // 177
        record.Unknown_178 = (byte)_extractor.GetUIntAt(_Field_D7_Slot);                        // 178
        record.Unknown_179 = _extractor.GetUIntAt(_Field_D8_Slot);                              // 179
        record.Unknown_180 = (byte)_extractor.GetUIntAt(_Field_DC_Slot);                        // 180
        record.Unknown_181 = (byte)_extractor.GetUIntAt(_Field_DD_Slot);                        // 181
        record.Unknown_182 = (byte)_extractor.GetUIntAt(_Field_DE_Slot);                        // 182
        record.Unknown_183 = (byte)_extractor.GetUIntAt(_Field_DF_Slot);                        // 183
        record.Unknown_184 = (byte)_extractor.GetUIntAt(_Field_E0_Slot);                        // 184
        record.Unknown_185 = _extractor.GetUIntAt(_Field_E4_Slot);                              // 185
        record.Unknown_186 = _extractor.GetUIntAt(_Field_184_Slot);                             // 186
        record.Unknown_187 = _extractor.GetUIntAt(_Field_188_Slot);                             // 187
        record.Unknown_188 = _extractor.GetUIntAt(_Field_F0_Slot);                              // 188
        record.Unknown_189 = (byte)_extractor.GetUIntAt(_Field_F5_Slot);                        // 189
        record.Unknown_190 = _extractor.GetUIntAt(_Field_618_Slot);                             // 190
        record.Unknown_191 = _extractor.GetStringAt(_String_61C_Slot, data);                          // 191
        record.Unknown_196 = (byte)_extractor.GetUIntAt(_Field_2C_Slot);                        // 196
        record.Unknown_198 = _extractor.GetUInt64At(_Field_30_Slot);                            // 198
        record.Unknown_199 = _extractor.GetUIntAt(_Field_48_Slot);                              // 199

        DebugLog.Write(LogChannel.Inventory, "BuildItemRecord: built record '" + record.Name + "' (" +
            record.Id + ")", LogLevel.Trace);

        return record;
    }

    ///////////////////////////////////////////////////////////////////////////////////////////////
    // BuildItemEffects
    //
    // Appends one ItemEffect to the record for each populated entry of the Effects gate of the
    // item in the extractor's active bag.  An entry whose spell id is 0xFFFFFFFF is empty and
    // is skipped.  The entry's position in the list (1 through 7) and its effect type together
    // select the category; a pairing with no category is logged at Error and not stored.
    // Re-enters itemGate at itemIndex before returning, so the active bag on exit matches the
    // active bag on entry.
    //
    // itemGate:   The gate whose instance holds the current item.
    // itemIndex:  The instance index of the current item within itemGate.
    // record:     The record receiving the effects.
    // data:       The application payload.
    ///////////////////////////////////////////////////////////////////////////////////////////////
    private void BuildItemEffects(GateHandle itemGate, uint itemIndex, ItemRecord record, ReadOnlySpan<byte> data)
    {
        const uint EmptySpellId = 0xFFFFFFFF;

        SlotId effectsSlot = _registry.IndexOfField(_extractor.CollectionOf(), "Effects");
        if (_extractor.IsPresent(effectsSlot) == false)
        {
            DebugLog.Write(LogChannel.Inventory, "BuildItemEffects: item " + record.Id +
                " has no Effects", LogLevel.Trace);
            return;
        }

        GateHandle effectsGate = _extractor.GetGateAt(effectsSlot);
        if (effectsGate.Exists == false)
        {
            DebugLog.Write(LogChannel.Inventory, "BuildItemEffects: item " + record.Id +
                " Effects slot present but no gate", LogLevel.Warn);
            return;
        }

        uint entryCount = _extractor.BagCount(effectsGate);

        for (uint entryIndex = 0; entryIndex < entryCount; entryIndex++)
        {
            _extractor.EnterGate(effectsGate, entryIndex);

            uint position = entryIndex + 1;
            uint spellId = _extractor.GetUIntAt(_Effect_SpellId_Slot);
            if (spellId == EmptySpellId)
            {
                DebugLog.Write(LogChannel.Inventory, "BuildItemEffects: item " + record.Id +
                    " effect " + position + " is empty", LogLevel.Trace);
                continue;
            }

            uint effectType = _extractor.GetUIntAt(_Effect_Type_Slot);
            ItemEffectCategory? category = (position, effectType) switch
            {
                (1u, 1u) => ItemEffectCategory.Clicky,
                (1u, 3u) => ItemEffectCategory.Expendable,
                (1u, 5u) => ItemEffectCategory.ClickyEquipRestricted,
                (2u, 0u) => ItemEffectCategory.Proc,
                (3u, 2u) => ItemEffectCategory.Worn,
                (4u, 6u) => ItemEffectCategory.Focus,
                (5u, 7u) => ItemEffectCategory.Scribable,
                (5u, 12u) => ItemEffectCategory.PetIllusion,
                (6u, 8u) => ItemEffectCategory.BardFocus,
                _ => null
            };

            if (category == null)
            {
                DebugLog.Write(LogChannel.Inventory, "BuildItemEffects: item " + record.Id + " '" +
                    record.Name + "' effect " + position + " type " + effectType + " spell " + spellId +
                    " has no category; not stored", LogLevel.Error);
                continue;
            }

            ItemEffect effect = new ItemEffect();
            effect.Category = category.Value;
            effect.SpellId = (SpellId)spellId;
            effect.Level = _extractor.GetUIntAt(_Effect_Level_Slot);
            effect.CastAsLevel = _extractor.GetUIntAt(_Effect_Level2_Slot);
            effect.MaxCharges = _extractor.GetUIntAt(_Effect_Max_Charges_Slot);
            effect.CastTimeMs = _extractor.GetUIntAt(_Effect_Casttime_Slot);
            effect.RecastTimeSeconds = _extractor.GetUIntAt(_Effect_Recasttime_Slot);
            effect.RecastType = _extractor.GetUIntAt(_Effect_Recasttype_Slot);
            effect.RecastDelaySeconds = _extractor.GetUIntAt(_Effect_Recastdelay_Slot);
            effect.Name = _extractor.GetStringAt(_Effect_Name_Slot, data);

            record.Effects.Add(effect);

            DebugLog.Write(LogChannel.Inventory, "BuildItemEffects: item " + record.Id + " effect " +
                position + " stored as " + effect.Category + ", spell " + spellId, LogLevel.Trace);
        }

        _extractor.EnterGate(itemGate, itemIndex);

        DebugLog.Write(LogChannel.Inventory, "BuildItemEffects: item " + record.Id + " has " +
            record.Effects.Count + " of " + entryCount + " effects populated", LogLevel.Trace);
    }

    ///////////////////////////////////////////////////////////////////////////////////////////////
    // BuildItemAugmentationSlots
    //
    // Appends one AugmentationSlot to the record for each populated bag of the AugmentFields
    // gate of the item in the extractor's active bag.  A bag whose type is 0 describes a slot
    // the item does not have and is skipped.  Index is the bag's position within the gate,
    // starting at 0.  A type with no AugmentationType value is logged at Warn and still stored.
    // Re-enters itemGate at itemIndex before returning, so the active bag on exit matches the
    // active bag on entry.
    //
    // itemGate:   The gate whose instance holds the current item.
    // itemIndex:  The instance index of the current item within itemGate.
    // record:     The record receiving the augmentation slots.
    ///////////////////////////////////////////////////////////////////////////////////////////////
    private void BuildItemAugmentationSlots(GateHandle itemGate, uint itemIndex, ItemRecord record)
    {
        SlotId augmentFieldsSlot = _registry.IndexOfField(_extractor.CollectionOf(), "AugmentFields");
        if (_extractor.IsPresent(augmentFieldsSlot) == false)
        {
            DebugLog.Write(LogChannel.Inventory, "BuildItemAugmentationSlots: item " + record.Id +
                " has no AugmentFields", LogLevel.Trace);
            return;
        }

        GateHandle augmentFieldsGate = _extractor.GetGateAt(augmentFieldsSlot);
        if (augmentFieldsGate.Exists == false)
        {
            DebugLog.Write(LogChannel.Inventory, "BuildItemAugmentationSlots: item " + record.Id +
                " AugmentFields slot present but no gate", LogLevel.Warn);
            return;
        }

        uint bagCount = _extractor.BagCount(augmentFieldsGate);

        for (uint bagIndex = 0; bagIndex < bagCount; bagIndex++)
        {
            _extractor.EnterGate(augmentFieldsGate, bagIndex);

            uint type = _extractor.GetUIntAt(_Augment_Type_Slot);
            if (type == 0u)
            {
                DebugLog.Write(LogChannel.Inventory, "BuildItemAugmentationSlots: item " + record.Id +
                    " slot " + bagIndex + " has type 0; not stored", LogLevel.Trace);
                continue;
            }

            AugmentationType augmentationType = (AugmentationType)type;
            if (Enum.IsDefined(augmentationType) == false)
            {
                DebugLog.Write(LogChannel.Inventory, "BuildItemAugmentationSlots: item " + record.Id + " '" +
                    record.Name + "' slot " + bagIndex + " has unknown type " + type, LogLevel.Warn);
            }

            AugmentationSlot slot = new AugmentationSlot();
            slot.Index = bagIndex;
            slot.Type = augmentationType;
            slot.Visible = _extractor.GetUIntAt(_Augment_Visible_Slot) != 0u;
            slot.Unknown_4 = _extractor.GetUIntAt(_Augment_Unknown_Slot);

            record.AugmentationSlots.Add(slot);

            DebugLog.Write(LogChannel.Inventory, "BuildItemAugmentationSlots: item " + record.Id + " slot " +
                bagIndex + " stored as type " + type + ", visible " + slot.Visible + ", unknown_4 " +
                slot.Unknown_4, LogLevel.Trace);
        }

        _extractor.EnterGate(itemGate, itemIndex);

        DebugLog.Write(LogChannel.Inventory, "BuildItemAugmentationSlots: item " + record.Id + " has " +
            record.AugmentationSlots.Count + " of " + bagCount + " slots populated", LogLevel.Trace);
    }

    ///////////////////////////////////////////////////////////////////////////////////////////
    // Describe
    //
    // Builds the inventory display tree for an OP_Inventory packet.  Extracts the packet,
    // walks the top-level Item List gate, and calls DescribeItem for each item so every item
    // and its nested children are built identically.  Each returned item node is added to the
    // root.  Releases the extraction before returning.
    //
    // data:      The application payload for the inventory packet.
    // metadata:  Packet metadata, used to resolve the owning character name.
    //
    // Returns:  The root display node titled with the character name.
    ///////////////////////////////////////////////////////////////////////////////////////////
    public override FieldDisplayNode Describe(ReadOnlySpan<byte> data, PacketMetadata metadata)
    {
        FieldDisplayNode root = new FieldDisplayNode();
        if (data.Length == 0)
        {
            return root;
        }

        try
        {
            GateHandle rootGate = _extractor.Extract(_top_level_gate, data);
            if (rootGate == GateHandle.None)
            {
                DebugLog.Write(LogChannel.Fields,
                    "InventoryHandler.Describe: extraction aborted, nothing to describe", LogLevel.Warn);
                return root;
            }

            SlotId itemListSlot = _registry.IndexOfField(_extractor.CollectionOf(), "Item List");

            GateHandle itemListGate = _extractor.GetGateAt(itemListSlot);
            if (itemListGate.Exists == true)
            {
                uint itemCount = _extractor.BagCount(itemListGate);
                DebugLog.Write(LogChannel.Opcodes, "Describe: Item List gate has " + itemCount + " items", LogLevel.Info);
                for (uint i = 0; i < itemCount; i++)
                {
                    FieldDisplayNode itemNode = DescribeItem(itemListGate, i, "Item " + (i + 1) + ": ", data);
                    root.AddChild(itemNode);
                }
            }
            else
            {
                DebugLog.Write(LogChannel.Opcodes, "Describe: no Item List gate", LogLevel.Warn);
            }
        }
        finally
        {
            _extractor.Release();
        }
        root.Text = "Inventory (" + metadata.CharacterName + ")";
        return root;
    }

    ///////////////////////////////////////////////////////////////////////////////////////////
    // DescribeItem
    //
    // Builds a display node for the item in the given gate's instance at itemIndex, then
    // descends into that item's ChildItems, recursing to build a child node for each.  Holds
    // its own gate handle and index in locals so the active bag is re-entered after each
    // descent, restoring position on unwind.  The caller supplies the title so top-level and
    // child items can be labelled differently.  Item fields are extracted by a helper.
    //
    // itemGate:   The gate whose instance holds this item.
    // itemIndex:  The instance index of this item within itemGate.
    // title:      The node title the caller has composed for this item.
    // data:       The application payload.
    //
    // Returns:  The item's display node, with any child items nested underneath.
    ///////////////////////////////////////////////////////////////////////////////////////////
    private FieldDisplayNode DescribeItem(GateHandle itemGate, uint itemIndex, string title, ReadOnlySpan<byte> data)
    {
        _extractor.EnterGate(itemGate, itemIndex);
        FieldDisplayNode itemNode = BuildItemNode(title, itemGate, itemIndex, data);

        SlotId childItemsSlot = GlassContext.PatchRegistry.IndexOfField(_extractor.CollectionOf(), "ChildItems");
        if (_extractor.IsPresent(childItemsSlot) == false)
        {
            DebugLog.Write(LogChannel.Opcodes, "DescribeItem: '" + title +
                     "' has no ChildItems", LogLevel.Trace);
            return itemNode;
        }

        GateHandle childItemsGate = _extractor.GetGateAt(childItemsSlot);
        if (childItemsGate.Exists == false)
        {
            DebugLog.Write(LogChannel.Opcodes, "DescribeItem: '" + title +
                     "' ChildItems slot present but no gate", LogLevel.Warn);
            return itemNode;
        }

        uint childCount = _extractor.BagCount(childItemsGate);

        // Process child item gates
        for (uint c = 0; c < childCount; c++)
        {
            _extractor.EnterGate(childItemsGate, c);

            SlotId childIndexSlot = GlassContext.PatchRegistry.IndexOfField(_extractor.CollectionOf(), "Child Index");
            uint childIndex = _extractor.GetUIntAt(childIndexSlot);

            SlotId childItemSlot = GlassContext.PatchRegistry.IndexOfField(_extractor.CollectionOf(), "Child Item");
            if (_extractor.IsPresent(childItemSlot) == false)
            {
                DebugLog.Write(LogChannel.Opcodes, "DescribeItem: child slot " + childIndex + " has no item", LogLevel.Trace);
                _extractor.EnterGate(childItemsGate, c);
                continue;
            }

            GateHandle singleItemGate = _extractor.GetGateAt(childItemSlot);
            if (singleItemGate.Exists == true)
            {
                FieldDisplayNode childNode = DescribeItem(singleItemGate, 0u, "Slot " + childIndex + ": ", data);
                itemNode.AddChild(childNode);
            }
        }

        return itemNode;
    }

    ///////////////////////////////////////////////////////////////////////////////////////////
    // BuildItemNode
    //
    // Builds a display node for the item in the extractor's active bag: a titled node with
    // the item's Lore field nested underneath.  The caller supplies a title prefix; this
    // method appends the item's Name to it.
    //
    // titlePrefix:  The title prefix the caller has composed (e.g. "Item 3: " or "Slot 5: ").
    // data:         The application payload.
    //
    // Returns:  The item's display node, with its Lore child attached.
    ///////////////////////////////////////////////////////////////////////////////////////////
    private FieldDisplayNode BuildItemNode(string titlePrefix, GateHandle itemGate, uint itemIndex, ReadOnlySpan<byte> data)
    {
        string itemName = _extractor.GetStringAt(_Item_Name_Slot, data);
        DebugLog.Write(LogChannel.Opcodes, "BuildItemNode: building node '" + titlePrefix +
                    itemName + "'", LogLevel.Trace);

        FieldDisplayNode itemNode = new FieldDisplayNode(titlePrefix + itemName);
        itemNode.AddByteRange(_extractor.GetByteRangeFor(_Item_Name_Slot));

        FieldNodes.AddStringNode(_extractor, _Item_Name_Slot, data, "Name", itemNode);
        FieldNodes.AddStringNode(_extractor, _Item_Lore_Slot, data, "Lore", itemNode);
        FieldNodes.AddStringNode(_extractor, _Item_String_Slot, data, "ID String", itemNode);
        FieldNodes.AddUIntNode(_extractor, _Item_ID_Slot, "ID", itemNode, "D");
        ItemType itemType = (ItemType)_extractor.GetUIntAt(_Item_Type1_Slot);
        FieldNodes.AddLabeledNode(_extractor, _Item_Type1_Slot, "Item Type: " + itemType.ToDisplayString() + 
            " (" + (uint)itemType + ")", itemNode);
        FieldNodes.AddUIntNode(_extractor, _Item_Type2_Slot, "Item Type2", itemNode);

        FieldDisplayNode locationSubtree = new FieldDisplayNode("Item Location");
        itemNode.AddChild(locationSubtree);

        AddWornSlotNode(_Usable_Slot_Mask, "Usable Slots", locationSubtree);

        uint mainPosition = _extractor.GetUIntAt(_Storage_Slot_Location_Slot);
        StorageSystem storageType = (StorageSystem) _extractor.GetUIntAt(_ContainerType_Slot);
        uint subPosition = _extractor.GetUIntAt(_SubPosition_Slot);
        uint augPosition = _extractor.GetUIntAt(_AugPosition_Slot);
        string storageText = Character.DescribeStorageLocation(storageType);
        string subPosText = Character.DescribePosition(subPosition);
        string augPosText = Character.DescribePosition(augPosition);

        String location = Character.DescribeLocation(storageType, mainPosition, subPosition, augPosition);

        FieldDisplayNode locationNode = new FieldDisplayNode("Item Location: " + location);
        locationNode.AddByteRange(_extractor.GetByteRangeFor(_Storage_Slot_Location_Slot));
        locationNode.AddByteRange(_extractor.GetByteRangeFor(_ContainerType_Slot));
        locationNode.AddByteRange(_extractor.GetByteRangeFor(_SubPosition_Slot));
        locationNode.AddByteRange(_extractor.GetByteRangeFor(_AugPosition_Slot));
        locationSubtree.AddChild(locationNode);


        FieldNodes.AddLabeledNode(_extractor, _ContainerType_Slot, "Storage: " + storageText +
            " (" + storageType + ")", locationSubtree);
        FieldNodes.AddUIntNode(_extractor, _Storage_Slot_Location_Slot, "Storage Slot", locationSubtree, "D");
        FieldNodes.AddLabeledNode(_extractor, _SubPosition_Slot, "SubPosition: " + subPosText +
            " (" + subPosition + ")", locationSubtree);
        FieldNodes.AddLabeledNode(_extractor, _AugPosition_Slot, "AugPosition: " + augPosText +
            " (" + augPosition + ")", locationSubtree);

        FieldNodes.AddUIntNode(_extractor, _Current_Stack_Size_Slot, "Current Stack Size", itemNode, "D");
        FieldNodes.AddUIntNode(_extractor, _Max_Stack_Size_Slot, "Max Stack Size", itemNode, "D");
        FieldNodes.AddUIntNode(_extractor, _ITFile_Slot, "IT File#", itemNode, "D");
        FieldNodes.AddUIntNode(_extractor, _Icon_ID_Slot, "Icon ID", itemNode);
        FieldNodes.AddUIntNode(_extractor, _Required_Level_Slot, "Required Level", itemNode, "D");
        FieldNodes.AddUIntNode(_extractor, _Recommended_Level_Slot, "Recommended Level", itemNode, "D");
        FieldNodes.AddFloatNode(_extractor, _Weight_Slot, "Weight", itemNode);
        FieldNodes.AddUIntNode(_extractor, _Remaining_Charges_Slot, "Remaining Charges", itemNode, "D");
        FieldNodes.AddUIntNode(_extractor, _Food_Drink_Value_Slot, "Food/Drink Value", itemNode, "D");
        AddSizeNode(_Size_Slot, "Size", itemNode);
        FieldNodes.AddUIntNode(_extractor, _Cost_Slot, "Cost", itemNode, "D");

        FieldNodes.AddUIntNode(_extractor, _Haste_Slot, "Haste Percent", itemNode, "D");

        FieldDisplayNode bagSubtree = new FieldDisplayNode("Bag Fields");
        itemNode.AddChild(bagSubtree);
        FieldNodes.AddUIntNode(_extractor, _Bag_Type_Slot, "Bag_Type", bagSubtree, "D");                      // 112
        FieldNodes.AddUIntNode(_extractor, _Bag_Space_Slot, "Bag Slots", bagSubtree, "D");                  // 113
        AddSizeNode(_Bag_Size_Slot, "Content Size", bagSubtree);                                            // 114
        FieldNodes.AddUIntNode(_extractor, _Weight_Reduction_Slot, "Weight Reduction (%)", bagSubtree, "D");    // 115

        FieldDisplayNode weaponSubtree = new FieldDisplayNode("Weapon Fields");
        itemNode.AddChild(weaponSubtree);
        FieldNodes.AddUIntNode(_extractor, _Weapon_Delay_Slot, "Delay", weaponSubtree, "D");
        FieldNodes.AddUIntNode(_extractor, _Base_Damage_Slot, "Base Damage", weaponSubtree, "D");
        FieldNodes.AddUIntNode(_extractor, _Weapon_Range_Slot, "Range", weaponSubtree, "D");
        FieldNodes.AddUIntNode(_extractor, _Backstab_Damage_Slot, "Backstab Dmg", weaponSubtree, "D");
        AddRatioNode(_Base_Damage_Slot, _Weapon_Delay_Slot, "Ratio", weaponSubtree);

        FieldDisplayNode saveSubtree = new FieldDisplayNode("Saves");
        itemNode.AddChild(saveSubtree);
        FieldNodes.AddIntNode(_extractor, _Save_Cold_Slot, "Save vs Cold", saveSubtree, "D");
        FieldNodes.AddIntNode(_extractor, _Save_Disease_Slot, "Save vs Disease", saveSubtree, "D");
        FieldNodes.AddIntNode(_extractor, _Save_Poison_Slot, "Save vs Poison", saveSubtree, "D");
        FieldNodes.AddIntNode(_extractor, _Save_Magic_Slot, "Save vs Magic", saveSubtree, "D");
        FieldNodes.AddIntNode(_extractor, _Save_Fire_Slot, "Save vs Fire", saveSubtree, "D");
        FieldNodes.AddUIntNode(_extractor, _Save_Corruption_Slot, "Save Corruption", saveSubtree, "D");

        FieldDisplayNode statModSubtree = new FieldDisplayNode("Stat Modifiers");
        itemNode.AddChild(statModSubtree);
        FieldNodes.AddIntNode(_extractor, _Plus_Strength_Slot, "Plus Strength", statModSubtree, "D");
        FieldNodes.AddIntNode(_extractor, _Plus_Stamina_Slot, "Plus Stamina", statModSubtree, "D");
        FieldNodes.AddIntNode(_extractor, _Plus_Agility_Slot, "Plus Agility", statModSubtree, "D");
        FieldNodes.AddIntNode(_extractor, _Plus_Dexterity_Slot, "Plus Dexterity", statModSubtree, "D");
        FieldNodes.AddIntNode(_extractor, _Plus_Charisma_Slot, "Plus Charisma", statModSubtree, "D");
        FieldNodes.AddIntNode(_extractor, _Plus_Intelligence_Slot, "Plus Intelligence", statModSubtree, "D");
        FieldNodes.AddIntNode(_extractor, _Plus_Wisdom_Slot, "Plus Wisdom", statModSubtree, "D");
        FieldNodes.AddIntNode(_extractor, _Plus_HP_Slot, "Plus HP", statModSubtree, "D");
        FieldNodes.AddIntNode(_extractor, _Plus_Mana_Slot, "Plus Mana", statModSubtree, "D");
        FieldNodes.AddIntNode(_extractor, _Plus_AC_Slot, "Plus AC", statModSubtree, "D");
        FieldNodes.AddIntNode(_extractor, _Plus_Endurance_Slot, "Plus Endurance", statModSubtree, "D");
        FieldNodes.AddUIntNode(_extractor, _Heroic_Strength_Slot, "Heroic Strength", statModSubtree, "D");
        FieldNodes.AddUIntNode(_extractor, _Heroic_Intelligence_Slot, "Heroic Intelligence", statModSubtree, "D");
        FieldNodes.AddUIntNode(_extractor, _Heroic_Wisdom_Slot, "Heroic Wisdom", statModSubtree, "D");
        FieldNodes.AddUIntNode(_extractor, _Heroic_Agility_Slot, "Heroic Agility", statModSubtree, "D");
        FieldNodes.AddUIntNode(_extractor, _Heroic_Dexterity_Slot, "Heroic Dexterity", statModSubtree, "D");
        FieldNodes.AddUIntNode(_extractor, _Heroic_Stamina_Slot, "Heroic Stamina", statModSubtree, "D");
        FieldNodes.AddUIntNode(_extractor, _Heroic_Charisma_Slot, "Heroic Charisma", statModSubtree, "D");
        FieldNodes.AddUIntNode(_extractor, _Plus_Attack_Slot, "Plus Attack", statModSubtree, "D");

        AddAugmentFields(itemGate, itemIndex, itemNode);
        AddItemEffects(itemGate, itemIndex, itemNode, data);
        AddEvolvingItem(itemGate, itemIndex, itemNode);

        FieldNodes.AddIntNode(_extractor, _HP_Regen_Slot, "HP Regen", itemNode, "D");
        FieldNodes.AddIntNode(_extractor, _Mana_Regen_Slot, "Mana Regen", itemNode, "D");

        AddClassListNode(_Class_Mask_Slot, "Class Mask", itemNode);
        AddRaceListNode(_Race_Mask_Slot, "Race Mask", itemNode);
        FieldNodes.AddUIntNode(_extractor, _Aug_Distiller_Needed, "Augmentation Distiller Needed", itemNode, "D");
        FieldNodes.AddUIntNode(_extractor, _Bard_Value_Slot, "Bard Value", itemNode, "D");
        FieldNodes.AddUIntNode(_extractor, _Color_Slot, "Color", itemNode);
        FieldNodes.AddUIntNode(_extractor, _Material_Slot, "Material", itemNode, "D");
        FieldNodes.AddUIntNode(_extractor, _Is_Tradeskill_Slot, "Used in Tradeskills", itemNode, "D");

        FieldNodes.AddUIntNode(_extractor, _Lore_Group_Slot, "Lore Group", itemNode, "X");


        EQSkill skillID = (EQSkill)_extractor.GetUIntAt(_Skill_Slot);

        FieldNodes.AddLabeledNode(_extractor, _Skill_Slot, "Skill: " + Skills.GetSkillName(skillID), itemNode);
        FieldNodes.AddUIntNode(_extractor, _Skill_Percent_Change_Slot, "Skill Percent Change", itemNode, "D");
        FieldNodes.AddUIntNode(_extractor, _Skill_Max_Change_Slot, "Skill Max Change", itemNode, "D");


        FieldNodes.AddUInt64Node(_extractor, _Field_7_Slot, "Field 7", itemNode, "?");
        FieldNodes.AddUIntNode(_extractor, _Field_8_Slot, "Field 8", itemNode, "?");
        FieldNodes.AddUIntNode(_extractor, _Field_9_Slot, "Field 9", itemNode, "?");
        FieldNodes.AddUInt64Node(_extractor, _Field_10_Slot, "Field 10", itemNode, "?");
        FieldNodes.AddUIntNode(_extractor, _Field_11_Slot, "Timestamp", itemNode);
        FieldNodes.AddUIntNode(_extractor, _IsAttuned_Slot, "Is Attuned", itemNode, "D");
        FieldNodes.AddUIntNode(_extractor, _Field_14_Slot, "Field 14", itemNode, "?");
        FieldNodes.AddUIntNode(_extractor, _Field_15_Slot, "Field 15", itemNode, "?");
        FieldNodes.AddUIntNode(_extractor, _Field_16_Slot, "Field 16", itemNode, "?");
        FieldNodes.AddUIntNode(_extractor, _Field_17_Slot, "Field 17", itemNode, "?");
        FieldNodes.AddUIntNode(_extractor, _Field_19_Slot, "Field 19", itemNode, "?");
        FieldNodes.AddUIntNode(_extractor, _Field_20_Slot, "Field 20", itemNode, "?");
        FieldNodes.AddUIntNode(_extractor, _Field_21_Slot, "Field 21", itemNode, "?");
        FieldNodes.AddUIntNode(_extractor, _Field_22_Slot, "Field 22", itemNode, "?");
        FieldNodes.AddUIntNode(_extractor, _Field_23_Slot, "Field 23", itemNode, "?");
        FieldNodes.AddUIntNode(_extractor, _Field_24_Slot, "Field 24", itemNode, "?");
        FieldNodes.AddUIntNode(_extractor, _IsCopied_Slot, "Is Copied", itemNode, "D");
        FieldNodes.AddUIntNode(_extractor, _Field_26_Slot, "Field 26", itemNode, "?");
        FieldNodes.AddUIntNode(_extractor, _Field_27_Slot, "Field 27", itemNode, "?");

        FieldNodes.AddUIntNode(_extractor, _DF_4_Slot, "DF 4", itemNode, "?");
        FieldNodes.AddUIntNode(_extractor, _DF_7_Slot, "DF 7", itemNode, "?");
        FieldNodes.AddUIntNode(_extractor, _Tradeable_Slot, "Tradeable", itemNode, "D");
        FieldNodes.AddUIntNode(_extractor, _Attuneable_Slot, "Attuneable", itemNode, "D");

        FieldNodes.AddUIntNode(_extractor, _DF_13_Slot, "DF 13", itemNode, "?");

        FieldNodes.AddUIntNode(_extractor, _Field_2C_Slot, "Field 2C", itemNode, "?");
        FieldNodes.AddUInt64Node(_extractor, _Field_30_Slot, "Field 30", itemNode, "?");
        FieldNodes.AddUIntNode(_extractor, _Field_48_Slot, "Field 48", itemNode, "?");
        FieldNodes.AddUIntNode(_extractor, _Field_D3_Slot, "Field D3", itemNode, "?");
        FieldNodes.AddUIntNode(_extractor, _Field_D4_Slot, "Field D4", itemNode, "?");
        FieldNodes.AddUIntNode(_extractor, _Field_D5_Slot, "Field D5", itemNode, "?");
        FieldNodes.AddUIntNode(_extractor, _Field_D6_Slot, "Field D6", itemNode, "?");
        FieldNodes.AddUIntNode(_extractor, _Field_D7_Slot, "Field D7", itemNode, "?");
        FieldNodes.AddUIntNode(_extractor, _Field_D8_Slot, "Field D8", itemNode, "?");
        FieldNodes.AddUIntNode(_extractor, _Field_DC_Slot, "Field DC", itemNode, "?");
        FieldNodes.AddUIntNode(_extractor, _Field_DD_Slot, "Field DD", itemNode, "?");
        FieldNodes.AddUIntNode(_extractor, _Field_DE_Slot, "Field DE", itemNode, "?");
        FieldNodes.AddUIntNode(_extractor, _Field_DF_Slot, "Field DF", itemNode, "?");
        FieldNodes.AddUIntNode(_extractor, _Field_E0_Slot, "Field E0", itemNode, "?");
        FieldNodes.AddUIntNode(_extractor, _Field_E4_Slot, "Field E4", itemNode, "?");

        FieldNodes.AddUIntNode(_extractor, _Field_F0_Slot, "Field F0", itemNode, "?");
        FieldNodes.AddUIntNode(_extractor, _Field_F4_Slot, "Field F4", itemNode, "?");
        FieldNodes.AddUIntNode(_extractor, _Field_F5_Slot, "Field F5", itemNode, "?");
        

        FieldNodes.AddUIntNode(_extractor, _Field_124_Slot, "Field 124", itemNode, "?");
        FieldNodes.AddUIntNode(_extractor, _Field_128_Slot, "Field 128", itemNode, "?");
        FieldNodes.AddUIntNode(_extractor, _Field_12C_Slot, "Field 12C", itemNode, "?");
        FieldNodes.AddUIntNode(_extractor, _Field_130_Slot, "Field 130", itemNode, "?");
        FieldNodes.AddUIntNode(_extractor, _Field_134_Slot, "Field 134", itemNode, "?");

        FieldNodes.AddUIntNode(_extractor, _Field_13C_Slot, "Field 13C", itemNode, "?");

        FieldNodes.AddUIntNode(_extractor, _Deity_Slot, "Deity Mask", itemNode, "X");

        FieldNodes.AddUIntNode(_extractor, _Is_Magic_Slot, "Is Magic", itemNode, "D");
        FieldNodes.AddUIntNode(_extractor, _Light_Slot, "Light", itemNode, "D");
        FieldNodes.AddUIntNode(_extractor, _Elemental_Dmg_Type_Slot, "Elemental Damage Type", itemNode, "D");
        FieldNodes.AddUIntNode(_extractor, _Elemental_Dmg_Amount_Slot, "Elemental Damage Amount", itemNode, "D");

        FieldNodes.AddUIntNode(_extractor, _Heal_Amount_Slot, "Plus Heal", itemNode, "D");
        FieldNodes.AddUIntNode(_extractor, _Spell_Damage_Slot, "Plus Spell Damage", itemNode, "D");
        FieldNodes.AddUIntNode(_extractor, _Field_184_Slot, "Field 184", itemNode, "?");
        FieldNodes.AddUIntNode(_extractor, _Field_188_Slot, "Field 188", itemNode, "?");
        FieldNodes.AddUIntNode(_extractor, _Prestige_Slot, "Prestige", itemNode, "D");

        FieldNodes.AddUIntNode(_extractor, _Field_198_Slot, "Field 198", itemNode, "?");
        FieldNodes.AddUIntNode(_extractor, _Field_19C_Slot, "Field 19C", itemNode, "?");
        FieldNodes.AddUIntNode(_extractor, _Field_1A0_Slot, "Field 1A0", itemNode, "?");
        FieldNodes.AddUIntNode(_extractor, _Material2_Slot, "Material2", itemNode, "D");

        FieldNodes.AddUIntNode(_extractor, _AugValue_Slot, "Aug Value", itemNode, "D");
        FieldNodes.AddUIntNode(_extractor, _Field_1DC_Slot, "Field 1DC", itemNode, "?");
        FieldNodes.AddUIntNode(_extractor, _AugRestriction_Slot, "Aug Restriction", itemNode, "D");

        FieldNodes.AddUIntNode(_extractor, _LDON_Theme_Slot, "LDON Theme", itemNode, "D");
        FieldNodes.AddUIntNode(_extractor, _LDON_Price_Slot, "LDON Price", itemNode, "D");
        FieldNodes.AddUIntNode(_extractor, _LDON_Sold_Slot, "LDON_Sold", itemNode, "D");
        FieldNodes.AddUIntNode(_extractor, _Field_1F4_Slot, "Field 1F4", itemNode, "?");
        FieldNodes.AddUIntNode(_extractor, _Field_1F8_Slot, "Field 1F8", itemNode, "?");
        FieldNodes.AddUIntNode(_extractor, _CharmFileID_Slot, "CharmFile ID", itemNode, "D");
        FieldNodes.AddStringNode(_extractor, _CharmFileName_Slot, data, "Charmfile Name", itemNode);

        // blob 4DC

        FieldNodes.AddFloatNode(_extractor, _Field_21C_Slot, "Field 21C", itemNode, "?");
        FieldNodes.AddUIntNode(_extractor, _Field_52C_Slot, "Field 52C", itemNode, "?");
        FieldNodes.AddUIntNode(_extractor, _Field_530_Slot, "Field 530", itemNode, "?");
        FieldNodes.AddUIntNode(_extractor, _Field_540_Slot, "Field 540", itemNode, "?");
        FieldNodes.AddUIntNode(_extractor, _Field_541_Slot, "Field 541", itemNode, "?");
        FieldNodes.AddStringNode(_extractor, _String_542_Slot, data, "String 542", itemNode);

        FieldNodes.AddUIntNode(_extractor, _Tribute_Slot, "Tribute", itemNode, "?");
        FieldNodes.AddUIntNode(_extractor, _Field_564_Slot, "Field 564", itemNode, "?");
        FieldNodes.AddUIntNode(_extractor, _FV_Nodrop_Slot, "FV No-Drop", itemNode, "D");

        FieldNodes.AddUIntNode(_extractor, _Unknown_66_Slot, "Field 57C", itemNode, "?");
        FieldNodes.AddUIntNode(_extractor, _Field_584_Slot, "Field 584", itemNode, "?");
        FieldNodes.AddUIntNode(_extractor, _Field_588_Slot, "Field 588", itemNode, "?");
        FieldNodes.AddUIntNode(_extractor, _Field_58C_Slot, "Field 58C", itemNode, "?");
        FieldNodes.AddUIntNode(_extractor, _Field_58D_Slot, "Field 58D", itemNode, "?");        // 130
        FieldNodes.AddUIntNode(_extractor, _Field_594_Slot, "Field 594", itemNode, "?");
        FieldNodes.AddUIntNode(_extractor, _Field_598_Slot, "Field 598", itemNode, "?");
        FieldNodes.AddUIntNode(_extractor, _Field_5A0_Slot, "Field 5A0", itemNode, "?");
        FieldNodes.AddUIntNode(_extractor, _Field_5A4_Slot, "Field 5A4", itemNode, "?");
        FieldNodes.AddUIntNode(_extractor, _Field_5A8_Slot, "Field 5A8", itemNode, "?");
        FieldNodes.AddUIntNode(_extractor, _Field_5A9_Slot, "Field 5A9", itemNode, "?");
        FieldNodes.AddUIntNode(_extractor, _Clairvoyance, "Clairvoyance", itemNode, "D");
        FieldNodes.AddUIntNode(_extractor, _Field_5b0_Slot, "Field 5B0", itemNode, "?");
        FieldNodes.AddUIntNode(_extractor, _Field_5b4_Slot, "Field 5B4", itemNode, "?");
        FieldNodes.AddUIntNode(_extractor, _Placeable2, "Placeable2", itemNode, "D");
        FieldNodes.AddUIntNode(_extractor, _Field_5bC_Slot, "Field 5BC", itemNode, "?");
        FieldNodes.AddUIntNode(_extractor, _Field_5C0_Slot, "Field 5C0", itemNode, "?");
        FieldNodes.AddUIntNode(_extractor, _Field_5C4_Slot, "Field 5C4", itemNode, "?");
        FieldNodes.AddFloatNode(_extractor, _Field_5C8_Slot, "Field 5C8", itemNode);
        FieldNodes.AddFloatNode(_extractor, _Field_5CC_Slot, "Field 5CC", itemNode);
        FieldNodes.AddUIntNode(_extractor, _Field_5D0_Slot, "Field 5D0", itemNode, "?");
        FieldNodes.AddUIntNode(_extractor, _Field_5D4_Slot, "Field 5D4", itemNode, "?");
        FieldNodes.AddStringNode(_extractor, _String_5D8_Slot, data, "String 5D8", itemNode);
        FieldNodes.AddUIntNode(_extractor, _Field_5F8_Slot, "Field 5F8", itemNode, "?");
        FieldNodes.AddUIntNode(_extractor, _Field_5FC_Slot, "Field 5FC", itemNode, "?");
        FieldNodes.AddUIntNode(_extractor, _Field_5FD_Slot, "Field 5FD", itemNode, "?");
        FieldNodes.AddUIntNode(_extractor, _Field_600_Slot, "Field 600", itemNode, "?");
        FieldNodes.AddFloatNode(_extractor, _Field_604_Slot, "Field 604", itemNode);
        FieldNodes.AddUIntNode(_extractor, _Field_608_Slot, "Field 608", itemNode, "?");
        FieldNodes.AddUIntNode(_extractor, _Field_60C_Slot, "Field 60C", itemNode, "?");
        FieldNodes.AddUIntNode(_extractor, _Field_610_Slot, "Field 610", itemNode, "?");
        FieldNodes.AddUIntNode(_extractor, _Field_614_Slot, "Field 614", itemNode, "?");
        FieldNodes.AddUIntNode(_extractor, _Field_618_Slot, "Field 618", itemNode, "?");
        FieldNodes.AddStringNode(_extractor, _String_61C_Slot, data, "String 61C", itemNode);
        FieldNodes.AddUIntNode(_extractor, _Field_65C_Slot, "Field 65C", itemNode, "?");
        FieldNodes.AddUIntNode(_extractor, _Child_Count_Slot, "Child Count", itemNode, "?");

        AddOptional4s(itemGate, itemIndex, itemNode);

        return itemNode;
    }

    ///////////////////////////////////////////////////////////////////////////////////////////
    // AddEvolvingItem
    //
    // Adds the EvolvingItem fields for the item in the extractor's active bag.  Resolves the
    // EvolvingItem gate slot on the active collection, and if the field is present and the gate
    // exists, enters the gate's single (Once) bag and adds each EvolvingItem field beneath the
    // supplied parent node.  Restores the item's bag before returning by re-entering itemGate
    // at itemIndex, so the active bag on exit matches the active bag on entry.
    //
    // itemGate:   The gate whose instance holds the current item.
    // itemIndex:  The instance index of the current item within itemGate.
    // parent:     The display node the EvolvingItem fields are added beneath.
    ///////////////////////////////////////////////////////////////////////////////////////////
    private void AddEvolvingItem(GateHandle itemGate, uint itemIndex, FieldDisplayNode parent)
    {
        SlotId evolvingSlot = GlassContext.PatchRegistry.IndexOfField(_extractor.CollectionOf(), "EvolvingItem");

        // Skip items that are not evolving
        if (_extractor.IsPresent(evolvingSlot) == false)
        {
            return;
        }

        GateHandle evolvingGate = _extractor.GetGateAt(evolvingSlot);
        if (evolvingGate.Exists == false)
        {
            DebugLog.Write(LogChannel.Opcodes, "AddEvolvingItem: EvolvingItem slot present but no gate", LogLevel.Warn);
            return;
        }

        uint bagCount = _extractor.BagCount(evolvingGate);
        if (bagCount == 0)
        {
            DebugLog.Write(LogChannel.Opcodes, "AddEvolvingItem: EvolvingItem gate has no bag", LogLevel.Warn);
            return;
        }

        _extractor.EnterGate(evolvingGate, 0u);

        FieldDisplayNode evolvingNode = new FieldDisplayNode("Evolving Item");
        parent.AddChild(evolvingNode);

        FieldNodes.AddUIntNode(_extractor, _Evolving_FinalItemID_Slot, "Final Item ID", evolvingNode, "D");
        FieldNodes.AddUIntNode(_extractor, _Evolving_Current_Rank_Slot, "Current Rank", evolvingNode, "D");
        FieldNodes.AddUIntNode(_extractor, _Evolving_Max_Rank_Slot, "Max Rank", evolvingNode, "D");
        FieldNodes.AddDoubleNode(_extractor, _Evolving_Progress_Slot, "Progress", evolvingNode);
        FieldNodes.AddUIntNode(_extractor, _Evolving_Timestamp_Slot, "Timestamp", evolvingNode, "X");

        // restore item bag
        _extractor.EnterGate(itemGate, itemIndex);
    }

    ///////////////////////////////////////////////////////////////////////////////////////////
    // AddAugmentFields
    //
    // Add the Augment fields for the item in the extractor's active bag.  Resolves the
    // AugmentFields gate slot on the active collection, and if the field is present and the
    // gate exists, iterates every bag under the gate.  Each bag is entered in turn and its
    // fields are added beneath a per-bag node under the supplied parent.  Restores the item's
    // bag before returning by re-entering itemGate at itemIndex, so the active bag on exit
    // matches the active bag on entry.
    //
    // itemGate:   The gate whose instance holds the current item.
    // itemIndex:  The instance index of the current item within itemGate.
    // parent:     The display node the AugmentFields nodes are added beneath.
    ///////////////////////////////////////////////////////////////////////////////////////////
    private void AddAugmentFields(GateHandle itemGate, uint itemIndex, FieldDisplayNode parent)
    {
        uint num_augment_slots = 0;

        SlotId augmentFieldsSlot = GlassContext.PatchRegistry.IndexOfField(_extractor.CollectionOf(), "AugmentFields");
        if (_extractor.IsPresent(augmentFieldsSlot) == false)
        {
            DebugLog.Write(LogChannel.Opcodes, "AddAugmentFields: no AugmentFields present", LogLevel.Trace);
            return;
        }

        GateHandle augmentFieldsGate = _extractor.GetGateAt(augmentFieldsSlot);
        if (augmentFieldsGate.Exists == false)
        {
            DebugLog.Write(LogChannel.Opcodes, "AddAugmentFields: AugmentFields slot present but no gate", LogLevel.Warn);
            return;
        }

        uint bagCount = _extractor.BagCount(augmentFieldsGate);
        FieldDisplayNode? augmentFieldsNode = null;

        for (uint bagIndex = 0; bagIndex < bagCount; bagIndex++)
        {
            _extractor.EnterGate(augmentFieldsGate, bagIndex);

            uint typeAsUInt = _extractor.GetUIntAt(_Augment_Type_Slot);
            AugmentationType type = (AugmentationType)typeAsUInt;
            if (type == 0)
            {
                continue;
            }
            num_augment_slots++;

            if (augmentFieldsNode == null)
            {
                augmentFieldsNode = new FieldDisplayNode();
            }
            FieldDisplayNode bagNode = new FieldDisplayNode("Type " + typeAsUInt + " Augment slot");

            augmentFieldsNode.AddChild(bagNode);

            FieldNodes.AddLabeledNode(_extractor, _Augment_Type_Slot, type.ToDisplayString() + " (" + typeAsUInt + ")", bagNode);
            FieldNodes.AddUIntNode(_extractor, _Augment_Type_Slot, "Type", bagNode, "D");
            FieldNodes.AddUIntNode(_extractor, _Augment_Visible_Slot, "Visible", bagNode, "D");
            FieldNodes.AddUIntNode(_extractor, _Augment_Unknown_Slot, "Unknown", bagNode, "?");
        }

        if (num_augment_slots == 1)
        {
            augmentFieldsNode!.Text = "1 Augment slot";
            parent.AddChild(augmentFieldsNode);
        }
        else if (num_augment_slots > 1)
        {
            augmentFieldsNode!.Text = num_augment_slots.ToString() + " Augment slots";
                    parent.AddChild(augmentFieldsNode);
        }
        DebugLog.Write(LogChannel.Opcodes, "AddAugmentFields: restoring item bag", LogLevel.Trace);
        _extractor.EnterGate(itemGate, itemIndex);
    }

    ///////////////////////////////////////////////////////////////////////////////////////////
    // AddItemEffects
    //
    // Adds the Effects for the item in the extractor's active bag.  Resolves the Effects gate
    // slot on the active collection, and if the field is present and the gate exists, iterates
    // every bag under the gate.  Each bag is entered in turn and its fields are added beneath a
    // per-bag node under the supplied parent.  Restores the item's bag before returning by
    // re-entering itemGate at itemIndex, so the active bag on exit matches the active bag on
    // entry.
    //
    // itemGate:   The gate whose instance holds the current item.
    // itemIndex:  The instance index of the current item within itemGate.
    // parent:     The display node the Effect nodes are added beneath.
    // data:       The application payload.
    ///////////////////////////////////////////////////////////////////////////////////////////
    private void AddItemEffects(GateHandle itemGate, uint itemIndex, FieldDisplayNode parent, ReadOnlySpan<byte> data)
    {
        int effects_seen = 0;

        SlotId effectsSlot = GlassContext.PatchRegistry.IndexOfField(_extractor.CollectionOf(), "Effects");
        if (_extractor.IsPresent(effectsSlot) == false)
        {
            DebugLog.Write(LogChannel.Opcodes, "AddItemEffects: no Effects present", LogLevel.Trace);
            return;
        }

        GateHandle effectsGate = _extractor.GetGateAt(effectsSlot);
        if (effectsGate.Exists == false)
        {
            DebugLog.Write(LogChannel.Opcodes, "AddItemEffects: Effects slot present but no gate", LogLevel.Warn);
            return;
        }

        uint bagCount = _extractor.BagCount(effectsGate);

        FieldDisplayNode effectNode = new FieldDisplayNode("Effects");

        for (uint bagIndex = 0; bagIndex < bagCount; bagIndex++)
        {
            _extractor.EnterGate(effectsGate, bagIndex);

            uint spell_id = _extractor.GetUIntAt(_Effect_SpellId_Slot);
            if (spell_id == 0xFFFFFFFF)
            {
                continue;
            }
            effects_seen++;

            FieldDisplayNode bagNode = new FieldDisplayNode("Effect " + (bagIndex + 1));
            effectNode.AddChild(bagNode);

            FieldNodes.AddUIntNode(_extractor, _Effect_SpellId_Slot, "Spell-ID", bagNode, "?");
            FieldNodes.AddUIntNode(_extractor, _Effect_Level_Slot, "Level", bagNode, "?");
            FieldNodes.AddUIntNode(_extractor, _Effect_Level2_Slot, "Cast as Level", bagNode, "D");
            FieldNodes.AddUIntNode(_extractor, _Effect_Type_Slot, "Effect Type", bagNode, "D");

            FieldNodes.AddUIntNode(_extractor, _Effect_Max_Charges_Slot, "Effect Max Charges", bagNode, "?");
            FieldNodes.AddUIntNode(_extractor, _Effect_Casttime_Slot, "Cast time (ms)", bagNode, "D");
            FieldNodes.AddUIntNode(_extractor, _Effect_Recasttime_Slot, "Recast time (s)", bagNode, "D");
            FieldNodes.AddUIntNode(_extractor, _Effect_Recasttype_Slot, "Timer", bagNode, "D");
            FieldNodes.AddUIntNode(_extractor, _Effect_Recastdelay_Slot, "Recast delay (s)", bagNode, "D");
            FieldNodes.AddStringNode(_extractor, _Effect_Name_Slot, data, "Name", bagNode);
            FieldNodes.AddUIntNode(_extractor, _Effect_Unknown7_Slot, "Unknown7", bagNode, "?");
        }
        _extractor.EnterGate(itemGate, itemIndex);

        if (effects_seen > 0)
        {
            parent.AddChild(effectNode);
        }
    }

    ///////////////////////////////////////////////////////////////////////////////////////////
    // AddOptional4s
    //
    // Adds the optional trailing 4-byte fields for the item in the extractor's active bag.
    // Resolves the optional-fields gate slot on the active collection, and if the field is
    // present and the gate exists, iterates every bag under the gate.  Each bag is entered in
    // turn and its single 4-byte value is added beneath a group node under the supplied
    // parent.  Restores the item's bag before returning by re-entering itemGate at itemIndex,
    // so the active bag on exit matches the active bag on entry.
    //
    // itemGate:   The gate whose instance holds the current item.
    // itemIndex:  The instance index of the current item within itemGate.
    // parent:     The display node the optional-field nodes are added beneath.
    ///////////////////////////////////////////////////////////////////////////////////////////
    private void AddOptional4s(GateHandle itemGate, uint itemIndex, FieldDisplayNode parent)
    {
        SlotId optionalSlot = GlassContext.PatchRegistry.IndexOfField(_extractor.CollectionOf(), "Optional_4ByteFields");
        if (_extractor.IsPresent(optionalSlot) == false)
        {
            DebugLog.Write(LogChannel.Opcodes, "AddOptional4s: no optional fields present", LogLevel.Trace);
            return;
        }
        GateHandle optionalGate = _extractor.GetGateAt(optionalSlot);
        if (optionalGate.Exists == false)
        {
            DebugLog.Write(LogChannel.Opcodes, "AddOptional4s: optional slot present but no gate", LogLevel.Warn);
            return;
        }
        uint bagCount = _extractor.BagCount(optionalGate);
        DebugLog.Write(LogChannel.Opcodes, "AddOptional4s: extracting " + bagCount + " optional fields", LogLevel.Trace);
        FieldDisplayNode optionalNode = new FieldDisplayNode("Optional 4-Byte Fields");
        parent.AddChild(optionalNode);
        for (uint bagIndex = 0; bagIndex < bagCount; bagIndex++)
        {
            _extractor.EnterGate(optionalGate, bagIndex);
            FieldNodes.AddUIntNode(_extractor, _Field_Optional_4_Byte_Slot, "Unknown", optionalNode, "?");
        }
        _extractor.EnterGate(itemGate, itemIndex);
    }

    ///////////////////////////////////////////////////////////////////////////////////////////
    // AddRatioNode
    //
    // Adds a synthetic node whose value is the quotient of two uint fields.  Reads the numerator
    // and denominator from the extractor, formats the quotient to two decimal places, and appends
    // the byte ranges of both source fields to the node.  A zero denominator displays "n/a" and
    // still records both ranges.
    //
    // numeratorSlot:    Slot of the numerator field.
    // denominatorSlot:  Slot of the denominator field.
    // label:            Display label for the node.
    // parent:           Node to append the new node under.
    ///////////////////////////////////////////////////////////////////////////////////////////
    private void AddRatioNode(SlotId numeratorSlot, SlotId denominatorSlot, string label, FieldDisplayNode parent)
    {
        uint numerator = _extractor.GetUIntAt(numeratorSlot);
        uint denominator = _extractor.GetUIntAt(denominatorSlot);

        string valueString;
        if (denominator == 0u)
        {
            valueString = "n/a";
        }
        else
        {
            double ratio = (double)numerator / (double)denominator;
            valueString = ratio.ToString("F2");
            DebugLog.Write(LogChannel.Fields,
                "AddRatioNode: '" + label + "' = " + numerator + "/" + denominator
                + " = " + valueString, LogLevel.Trace);
        }

        FieldDisplayNode newNode = new FieldDisplayNode(label + ": " + valueString);
        newNode.AddByteRange(_extractor.GetByteRangeFor(numeratorSlot));
        newNode.AddByteRange(_extractor.GetByteRangeFor(denominatorSlot));
        parent.AddChild(newNode);
    }


    ///////////////////////////////////////////////////////////////////////////////////////////
    // AddWornSlot
    //
    // Builds a display node for a mask of worn slots.
    //
    // slotId:  The slot to extract
    // label:   The label to use in the new display node
    // parent   The display node's parent
    ///////////////////////////////////////////////////////////////////////////////////////////
    private void AddWornSlotNode(SlotId slotId, string label, FieldDisplayNode parent)
    {
        uint value = _extractor.GetUIntAt(slotId);
        string slots = DecodeSlotMask(value);
        FieldDisplayNode newNode = new FieldDisplayNode(label + ": (" + value.ToString("X4") + ") " + slots);
        newNode.AddByteRange(_extractor.GetByteRangeFor(slotId));
        parent.AddChild(newNode);
    }

    const uint SLOT_L_Ear = 1 << 1;
    const uint SLOT_Head = 1 << 2;
    const uint SLOT_Face = 1 << 3;
    const uint SLOT_R_Ear = 1 << 4;
    const uint SLOT_Neck = 1 << 5;
    const uint SLOT_Shoulder = 1 << 6;
    const uint SLOT_Arms = 1 << 7;
    const uint SLOT_Back = 1 << 8;
    const uint SLOT_L_Wrist = 1 << 9;
    const uint SLOT_R_Wrist = 1 << 10;
    const uint SLOT_Range = 1 << 11;
    const uint SLOT_Hands = 1 << 12;
    const uint SLOT_Primary = 1 << 13;
    const uint SLOT_Secondary = 1 << 14;
    const uint SLOT_L_Finger = 1 << 15;
    const uint SLOT_R_Finger = 1 << 16;
    const uint SLOT_Chest = 1 << 17;
    const uint SLOT_Legs = 1 << 18;
    const uint SLOT_Feet = 1 << 19;
    const uint SLOT_Waist = 1 << 20;
    const uint SLOT_Ammo = 1 << 21;
    const uint SLOT_Power_Source = 1 << 22;

    private string DecodeSlotMask(uint mask)
    {
        List<string> slots = new List<string>();

        if ((mask & SLOT_L_Ear) != 0)
        {
            slots.Add("L-Ear");
        }
        if ((mask & SLOT_R_Ear) != 0)
        {
            slots.Add("R-Ear");
        }
        if ((mask & SLOT_Head) != 0)
        {
            slots.Add("Head");
        }
        if ((mask & SLOT_Face) != 0)
        {
            slots.Add("Face");
        }
        if ((mask & SLOT_Neck) != 0)
        {
            slots.Add("Neck");
        }
        if ((mask & SLOT_Shoulder) != 0)
        {
            slots.Add("Shoulder");
        }
        if ((mask & SLOT_Arms) != 0)
        {
            slots.Add("Arms");
        }
        if ((mask & SLOT_Back) != 0)
        {
            slots.Add("Back");
        }
        if ((mask & SLOT_L_Wrist) != 0)
        {
            slots.Add("L-Wrist");
        }
        if ((mask & SLOT_R_Wrist) != 0)
        {
            slots.Add("R-Wrist");
        }
        if ((mask & SLOT_Range) != 0)
        {
            slots.Add("Range");
        }
        if ((mask & SLOT_Hands) != 0)
        {
            slots.Add("Hands");
        }
        if ((mask & SLOT_Primary) != 0)
        {
            slots.Add("Primary");
        }
        if ((mask & SLOT_Secondary) != 0)
        {
            slots.Add("Secondary");
        }
        if ((mask & SLOT_L_Finger) != 0)
        {
            slots.Add("L-Finger");
        }
        if ((mask & SLOT_R_Finger) != 0)
        {
            slots.Add("R-Finger");
        }
        if ((mask & SLOT_Chest) != 0)
        {
            slots.Add("Chest");
        }
        if ((mask & SLOT_Legs) != 0)
        {
            slots.Add("Legs");
        }
        if ((mask & SLOT_Feet) != 0)
        {
            slots.Add("Feet");
        }
        if ((mask & SLOT_Waist) != 0)
        {
            slots.Add("Waist");
        }
        if ((mask & SLOT_Ammo) != 0)
        {
            slots.Add("Ammo");
        }
        if ((mask & SLOT_Power_Source) != 0)
        {
            slots.Add("Power Source");
        }
        return string.Join(",", slots);
    }

    ///////////////////////////////////////////////////////////////////////////////////////////
    // AddRaceListNode
    //
    // Builds a display node for a mask of race names.
    //
    // slotId:  The slot to extract
    // label:   The label to use in the new display node
    // parent   The display node's parent
    ///////////////////////////////////////////////////////////////////////////////////////////
    private void AddRaceListNode(SlotId slotId, string label, FieldDisplayNode parent)
    {
        uint value = _extractor.GetUIntAt(slotId);
        string slots = DecodeRaceMask(value);
        FieldDisplayNode newNode = new FieldDisplayNode(label + ": (" + value.ToString("X4") + ") " + slots);
        newNode.AddByteRange(_extractor.GetByteRangeFor(slotId));
        parent.AddChild(newNode);
    }

    const uint RACE_Drakkin = 1 << 15;
    const uint RACE_Froglok = 1 << 14;
    const uint RACE_VahShir = 1 << 13;
    const uint RACE_Iksar = 1 << 12;
    const uint RACE_Gnome = 1 << 11;
    const uint RACE_Halfling = 1 << 10;
    const uint RACE_Ogre = 1 << 9;
    const uint RACE_Troll = 1 << 8;
    const uint RACE_Dwarf = 1 << 7;
    const uint RACE_HalfElf = 1 << 6;
    const uint RACE_DarkElf = 1 << 5;
    const uint RACE_HighElf = 1 << 4;
    const uint RACE_WoodElf = 1 << 3;
    const uint RACE_Erudite = 1 << 2;
    const uint RACE_Barbarian = 1 << 1;
    const uint RACE_Human = 1;
    private string DecodeRaceMask(uint mask)
    {
        List<string> races = new List<string>();

        if ((mask & RACE_Drakkin) != 0)
        {
            races.Add("Drakkin");
        }
        if ((mask & RACE_Froglok) != 0)
        {
            races.Add("Froglok");
        }
        if ((mask & RACE_VahShir) != 0)
        {
            races.Add("Vah Shir");
        }
        if ((mask & RACE_Iksar) != 0)
        {
            races.Add("Iksar");
        }
        if ((mask & RACE_Gnome) != 0)
        {
            races.Add("Gnome");
        }
        if ((mask & RACE_Halfling) != 0)
        {
            races.Add("Halfling");
        }
        if ((mask & RACE_Ogre) != 0)
        {
            races.Add("Ogre");
        }
        if ((mask & RACE_Troll) != 0)
        {
            races.Add("Troll");
        }
        if ((mask & RACE_Dwarf) != 0)
        {
            races.Add("Dwarf");
        }
        if ((mask & RACE_HalfElf) != 0)
        {
            races.Add("Half Elf");
        }
        if ((mask & RACE_DarkElf) != 0)
        {
            races.Add("Dark Elf");
        }
        if ((mask & RACE_HighElf) != 0)
        {
            races.Add("High Elf");
        }
        if ((mask & RACE_WoodElf) != 0)
        {
            races.Add("Wood Elf");
        }
        if ((mask & RACE_Erudite) != 0)
        {
            races.Add("Erudite");
        }
        if ((mask & RACE_Barbarian) != 0)
        {
            races.Add("Barbarian");
        }
        if ((mask & RACE_Human) != 0)
        {
            races.Add("Human");
        }
        return string.Join(",", races);
    }

    const uint CLASS_Berserker = 1 << 15;
    const uint CLASS_Beastlord = 1 << 14;
    const uint CLASS_Enchanter = 1 << 13;
    const uint CLASS_Magician = 1 << 12;
    const uint CLASS_Wizard = 1 << 11;
    const uint CLASS_Necromancer = 1 << 10;
    const uint CLASS_Shaman = 1 << 9;
    const uint CLASS_Rogue = 1 << 8;
    const uint CLASS_Bard = 1 << 7;
    const uint CLASS_Monk = 1 << 6;
    const uint CLASS_Druid = 1 << 5;
    const uint CLASS_ShadowKnight = 1 << 4;
    const uint CLASS_Ranger = 1 << 3;
    const uint CLASS_Paladin = 1 << 2;
    const uint CLASS_Cleric = 1 << 1;
    const uint CLASS_Warrior = 1;

    ///////////////////////////////////////////////////////////////////////////////////////////
    // AddClassListNode
    //
    // Builds a display node for a mask of class names.
    //
    // slotId:  The slot to extract
    // label:   The label to use in the new display node
    // parent   The display node's parent
    ///////////////////////////////////////////////////////////////////////////////////////////
    private void AddClassListNode(SlotId slotId, string label, FieldDisplayNode parent)
    {
        uint value = _extractor.GetUIntAt(slotId);
        string slots = DecodeClassMask(value);
        FieldDisplayNode newNode = new FieldDisplayNode(label + ": (" + value.ToString("X4") + ") " + slots);
        newNode.AddByteRange(_extractor.GetByteRangeFor(slotId));
        parent.AddChild(newNode);
    }
    private string DecodeClassMask(uint mask)
    {
        List<string> classes = new List<string>();

        if ((mask & CLASS_Berserker) != 0)
        {
            classes.Add("Berserker");
        }
        if ((mask & CLASS_Beastlord) != 0)
        {
            classes.Add("Beastlord");
        }
        if ((mask & CLASS_Enchanter) != 0)
        {
            classes.Add("Enchanter");
        }
        if ((mask & CLASS_Magician) != 0)
        {
            classes.Add("Magician");
        }
        if ((mask & CLASS_Wizard) != 0)
        {
            classes.Add("Wizard");
        }
        if ((mask & CLASS_Necromancer) != 0)
        {
            classes.Add("Necromancer");
        }
        if ((mask & CLASS_Shaman) != 0)
        {
            classes.Add("Shaman");
        }
        if ((mask & CLASS_Rogue) != 0)
        {
            classes.Add("Rogue");
        }
        if ((mask & CLASS_Bard) != 0)
        {
            classes.Add("Bard");
        }
        if ((mask & CLASS_Monk) != 0)
        {
            classes.Add("Monk");
        }
        if ((mask & CLASS_Druid) != 0)
        {
            classes.Add("Druid");
        }
        if ((mask & CLASS_ShadowKnight) != 0)
        {
            classes.Add("Shadow Knight");
        }
        if ((mask & CLASS_Ranger) != 0)
        {
            classes.Add("Ranger");
        }
        if ((mask & CLASS_Paladin) != 0)
        {
            classes.Add("Paladin");
        }
        if ((mask & CLASS_Cleric) != 0)
        {
            classes.Add("Cleric");
        }
        if ((mask & CLASS_Warrior) != 0)
        {
            classes.Add("Warrior");
        }
        return string.Join(",", classes.ToArray());
    }

    private static readonly string[] ItemSizeNames = { "Tiny", "Small", "Medium", "Large", "Giant" };

    ///////////////////////////////////////////////////////////////////////////////////////////
    // AddSizeNode
    //
    // Builds a display node for an item size.
    //
    // slotId:  The slot to extract
    // label:   The label to use in the new display node
    // parent   The display node's parent
    ///////////////////////////////////////////////////////////////////////////////////////////
    private void AddSizeNode(SlotId slotId, string label, FieldDisplayNode parent)
    {
        uint value = _extractor.GetUIntAt(slotId);
        string size = DecodeItemSize(value);
        FieldDisplayNode newNode = new FieldDisplayNode(label + ": " + size);
        newNode.AddByteRange(_extractor.GetByteRangeFor(slotId));
        parent.AddChild(newNode);
    }

    ///////////////////////////////////////////////////////////////////////////////////////////
    // DecodeItemSize
    //
    // Returns the display string for an item size value: the size name with the numeric value
    // in parentheses, or "Unknown" with the value when it is outside the known range.
    //
    // size:     The item size value.
    // returns:  The display string.
    ///////////////////////////////////////////////////////////////////////////////////////////
    private string DecodeItemSize(uint size)
    {
        if (size < (uint)ItemSizeNames.Length)
        {
            return ItemSizeNames[size] + " (" + size + ")";
        }

        DebugLog.Write(LogChannel.Fields,
            "DecodeItemSize: unknown size " + size, LogLevel.Warn);
        return "Unknown (" + size + ")";
    }
}
