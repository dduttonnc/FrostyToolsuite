// [DAV fix] which depth-only vertex layouts the game draws each shader with. Read off every skinned
// depth-only section in the game: 131 shaders, 23 layouts, 431 pairs. A material whose shader is not in
// here, or whose depth copy would be a pair the game never ships, is left as it is.
using System;
using System.Collections.Generic;

namespace MeshSetPlugin.Resources
{
    internal static class ShippedDepthLayouts
    {
        // one element per stream, at the start of it, in this order
        private static readonly string[] s_layouts =
        {
            "Pos/Float3 BoneIndices/UShort4",
            "Pos/Half4 BoneIndices/UShort4",
            "Pos/Float3 BoneIndices/UShort4 BoneWeights/UByte4N",
            "Pos/Float3 BoneIndices/UShort4 TexCoord0/Float2",
            "Pos/Half4 BoneIndices/UShort4 BoneWeights/UByte4N",
            "Pos/Half4 BoneIndices/UShort4 TexCoord0/Half2",
            "Pos/Float3 BoneIndices/UShort4 BoneWeights/UByte4N TexCoord0/Float2",
            "Pos/Float3 BoneIndices/UShort4 BoneWeights/UByte4N TexCoord0/Half2",
            "Pos/Half4 BoneIndices/UShort4 BoneWeights/UByte4N TexCoord0/Half2",
            "Pos/Float3 BoneIndices/UShort4 BoneIndices2/UShort4 BoneWeights/UByte4N BoneWeights2/UByte4N",
            "Pos/Float3 BoneIndices/UShort4 BoneWeights/UByte4N TexCoord0/Half2 TexCoord1/Half2",
            "Pos/Half4 BoneIndices/UShort4 BoneIndices2/UShort4 BoneWeights/UByte4N BoneWeights2/UByte4N",
            "Pos/Half4 BoneIndices/UShort4 BoneWeights/UByte4N Color0/UByte4N TexCoord0/Half2",
            "Pos/Float3 BoneIndices/UShort4 BoneIndices2/UShort4 BoneWeights/UByte4N BoneWeights2/UByte4N TexCoord0/Float2",
            "Pos/Float3 BoneIndices/UShort4 BoneIndices2/UShort4 BoneWeights/UByte4N BoneWeights2/UByte4N TexCoord0/Half2",
            "Pos/Half4 BoneIndices/UShort4 BoneIndices2/UShort4 BoneWeights/UByte4N BoneWeights2/UByte4N TexCoord0/Half2",
            "Pos/Half4 BoneIndices/UShort4 BoneWeights/UByte4N Normal/Half4 TexCoord0/Half2 DisplacementMapTexCoord/Float4",
            "Pos/Float3 BoneIndices/UShort4 BoneIndices2/UShort4 BoneWeights/UByte4N BoneWeights2/UByte4N Color0/UByte4N TexCoord0/Half2",
            "Pos/Float3 BoneIndices/UShort4 BoneIndices2/UShort4 BoneWeights/UByte4N BoneWeights2/UByte4N TexCoord0/Half2 TexCoord1/Half2",
            "Pos/Half4 BoneIndices/UShort4 BoneIndices2/UShort4 BoneWeights/UByte4N BoneWeights2/UByte4N Color0/UByte4N TexCoord0/Half2",
            "Pos/Half4 BinormalSign/Half4 BoneIndices/UShort4 BoneWeights/UByte4N Color0/UByte4N Normal/Half4 TexCoord0/Half2 TexCoord1/Half2",
            "Pos/Half4 BinormalSign/Half4 BoneIndices/UShort4 BoneIndices2/UShort4 BoneWeights/UByte4N BoneWeights2/UByte4N Color0/UByte4N Normal/Half4 TexCoord0/Half2 TexCoord1/Half2",
            "Pos/Half4 BinormalSign/Half4 BoneIndices/UShort4 BoneIndices2/UShort4 BoneWeights/UByte4N BoneWeights2/UByte4N Normal/Half4 TexCoord0/Half2 TexCoord1/Half2 Color0/UByte4N",
        };

        // shader asset guid, its layouts above as a bit each, and its name for the log
        private static readonly string[] s_shaders =
        {
            "0171c982-e26a-4be0-9347-ab7f902f8e56 000002 Biomes/Caves/_Textures/SP_Crystal_Lyrium_Vein_Blue_2",
            "333174d0-5ec1-4be9-9658-d80328ea18a2 000002 Biomes/Caves/_Textures/SP_Crystal_Lyrium_Vein_Red_2",
            "ca8becc3-55f5-4945-bbe2-1af7f37d5d26 100010 Biomes/Desert/Foliage/_Textures/Sh_Bark_Dogwood_01",
            "fa31de02-7bcf-4562-9062-299e45865ca0 100100 Biomes/Desert/Foliage/_Textures/Sh_Canopy_Dogwood_01",
            "7524e29d-0bcc-4c33-9b22-2a0524ed90ff 000010 Biomes/Forest/Foliage/_Textures/Sh_Bark_Birch_01",
            "c2ccf0eb-9f7d-4bdb-bd82-c6fe44ec57f6 000010 Biomes/Forest/Foliage/_Textures/Sh_Bark_Birch_02",
            "ed7a4401-5af8-42d1-ba82-2e207111ef31 300000 Biomes/Forest/Foliage/_Textures/Sh_Bark_Spruce_01",
            "329f1f11-6f64-4c20-8e5b-37323c5d7e49 100100 Biomes/Forest/Foliage/_Textures/Sh_Canopy_Birch_01",
            "77d8d251-cc42-4290-a45c-f4042ad6223b 100000 Biomes/Forest/Foliage/_Textures/Sh_Canopy_Spruce_01_Wind",
            "21ef24a1-674f-4a8c-abca-7b051c035648 200000 Biomes/Forest/Foliage/_Textures/Sh_Canopy_Spruce_02_Wind",
            "274de8fe-1326-464a-a83d-8c464a6237af 200000 Biomes/Forest/Foliage/_Textures/Sh_Trunk_Spruce_02",
            "d3834978-59ba-4615-9d3b-aca2f676c709 000A10 Factions/Blight/Props/Creep/Textures/SP_Bli_Creep_Tendrils_CalcifyAnim",
            "acf5b3c9-933e-4b53-b636-12d66519c23d 000810 Factions/Blight/Props/Creep/Textures/SP_Bli_Creep_Tendrils_CalcifyAnimActive",
            "d31928d9-cad3-43c2-8012-ae71a589578b 000010 Factions/Blight/Props/Creep/Textures/SP_Prp_Bli_Creep_Active_01_OBSOLETE",
            "e92ce74f-87eb-4229-8c1e-0362ec54a12c 000002 Factions/Elvahn/Architecture/Arlathan_Temples/_Textures/SP_Til_Elv_Arlathan_Floor01_Broken",
            "3c1171ef-0f41-4a8b-b4ce-70e16de27aa1 000002 Factions/Elvahn/Architecture/Arlathan_Temples/_Textures/SP_Til_Elv_Arlathan_Temples_Floor01",
            "54981041-c2e7-4cc9-aa4a-1a44b09a65cf 000010 Factions/Elvahn/Props/_Textures/SP_Elv_GeneratorBeam",
            "6593c472-1b2b-4f23-a460-8ba278f94100 000002 Factions/Ferelden/Architecture/Village/_Textures/SP_Til_Fer_Splintered_Wood_01",
            "3dacd70a-6c6d-48c5-8a87-9daca7973bbe 000002 Factions/Ferelden/Props/_Textures/SP_Prp_Fer_WattleFence_01",
            "fba6b0b5-696a-4710-8e53-8d15c6afa25e 000002 Factions/GreyWarden/Architecture/Fortress/_Textures/SP_Til_FortBricks_01",
            "975cb2af-d28e-4cda-acbb-59d46758e9c4 000002 Factions/GreyWarden/Architecture/Fortress/_Textures/SP_Til_FortBricks_Dmg_04",
            "3c43431f-2af8-40c9-b9b6-0a42f205c277 000002 Factions/GreyWarden/Architecture/Fortress/_Textures/Til_Gre_Trim_01",
            "b1fadf58-6e01-481f-9610-d254ca3aac3e 000002 Factions/Mournwatch/Architecture/Necropolis/_Textures/SP_Til_MrwTrim_01",
            "5ee41ceb-a219-4ce0-bef6-84aef764f2da 000002 Factions/Mournwatch/Architecture/Necropolis/_Textures/SP_Til_MrwTrim_02",
            "cd56b3af-2e6e-4521-bdfd-5835b835367f 000012 Factions/Tevinter/Props/_Textures/SP_Tev_Crystals",
            "0eec5154-de7f-4dd3-bcb6-19b82ad3b79b 000002 Factions/Tevinter/Props/_Textures/SP_Tev_VaseBuff_01",
            "43f196e5-f2a4-47c1-a5a0-44d19af3eb19 000002 Factions/Tevinter/Props/_Textures/SP_Tev_VaseHealing_01",
            "3cb4e798-69e0-4e7e-b83e-de3fc423371f 000010 Prototype/BoxCreature/Proxy_Tint_BoxCreature_Master",
            "f3e38e2b-cf72-40ae-b641-05eab07f2543 000002 Prototype/Narrative/PreVis/MiscAssets/ASPrevis_GreyShader_Root",
            "bf1c19f3-a471-482f-99af-3733709accc2 00CB96 Shaders/Characters/Master_Shaders/Character_Wardrobe_Master",
            "5c665d88-fe38-4515-b8b1-0713fd6a558f 0AF188 Shaders/Characters/Master_Shaders/Character_Wardrobe_Master_2Sided_Alpha",
            "3414f095-1b5d-48f0-aebb-bb1e284c3079 089000 Shaders/Characters/Master_Shaders/Character_Wardrobe_Master_2Sided_Alpha_Swarm",
            "4b01f0eb-87d4-4ebf-81c3-45c00a0b394d 02C188 Shaders/Characters/Master_Shaders/Character_Wardrobe_Master_Alpha",
            "b52616c5-f430-4fdf-a3b7-62b8b6f9be2e 000205 Shaders/Characters/Master_Shaders/Character_Wardrobe_Master_Detail",
            "45532939-0c36-4024-82df-7c630a7d16b3 000004 Shaders/Characters/Master_Shaders/Character_Wardrobe_Master_Glint",
            "afb93c71-12a6-4e13-9fd5-1725ab5dfed1 004A94 Shaders/Characters/Master_Shaders/Character_Wardrobe_Master_Spirit_Opaque",
            "1ea570a1-6615-49d3-ac0d-8264f1d2ded2 000010 Shaders/Characters/Master_Shaders/Character_Wardrobe_Master_Spirit_Swarm",
            "c9be9590-ea5b-49b2-8a46-925b23262d07 000814 Shaders/Characters/Master_Shaders/Character_Wardrobe_Master_Swarm",
            "4cedacde-a039-49ec-8084-0be0d3de1c36 00E180 Shaders/Characters/Master_Shaders/Creature_BodySkin_Blighted_Master",
            "f5ae6b29-227d-41f5-81c4-8b91928c8b93 008000 Shaders/Characters/Master_Shaders/Creature_BodySkin_Blighted_Master_NoGlow",
            "010a035c-302d-4688-ac10-3c40c1875cd5 00E140 Shaders/Characters/Master_Shaders/Creature_BodySkin_Master",
            "9623026a-e9d3-4889-ae7e-7a441371a3f7 008100 Shaders/Characters/Master_Shaders/Creature_BodySkin_Master_Swarm",
            "85c0bf12-59e0-4316-b47a-c558e5c009e8 00E140 Shaders/Characters/Master_Shaders/Creature_BodySkin_Master_WeaponGlow",
            "f2864d86-c16f-4881-8c57-dcfc3c6220b2 040400 Shaders/Characters/Master_Shaders/DoT_Variations/Cine/Human_FacialHair_Master_Emissive",
            "8232b3f8-8bb2-4ee8-a8b4-5c4a2ffabea2 00C180 Shaders/Characters/Master_Shaders/DoT_Variations/Cine/Human_Hair_Master_Emissive",
            "91b79ab7-1f6a-4e76-a00f-372d9b4f64f0 08F180 Shaders/Characters/Master_Shaders/DoT_Variations/Decay/Character_Wardrobe_Master_2Sided_Alpha_Decay_VAR",
            "b5c5f0d5-726d-4356-87a7-d2d01e6baa8f 02C180 Shaders/Characters/Master_Shaders/DoT_Variations/Decay/Character_Wardrobe_Master_Alpha_Decay_VAR",
            "62b06240-a6f5-4911-937b-b071bd6a4cea 000A16 Shaders/Characters/Master_Shaders/DoT_Variations/Decay/Character_Wardrobe_Master_Decay_VAR",
            "e81cb598-de7a-4c32-9b6b-52b10b68f5ba 00E180 Shaders/Characters/Master_Shaders/DoT_Variations/Decay/Creature_BodySkin_Blighted_Master_Decay_Var",
            "5ddf4d64-e311-4a59-8549-fd2d78c8d06d 00E140 Shaders/Characters/Master_Shaders/DoT_Variations/Decay/Creature_BodySkin_Master_Decay_VAR",
            "64a549cf-56bd-4380-8b17-45137a76f445 00E180 Shaders/Characters/Master_Shaders/DoT_Variations/Decay/Human_BodySkin_Master_Decay_VAR",
            "b6dbf32d-87e8-48d1-bf67-5b8b6af4567b 08F180 Shaders/Characters/Master_Shaders/DoT_Variations/DIssolve/Character_Wardrobe_Master_2Sided_Alpha_Dissolve_VAR",
            "b75726e2-3fe0-4e50-bb59-515155d347bc 02C180 Shaders/Characters/Master_Shaders/DoT_Variations/DIssolve/Character_Wardrobe_Master_Alpha_Dissolve_VAR",
            "ccdace90-17d7-4244-8682-451a6e0f3e52 00E180 Shaders/Characters/Master_Shaders/DoT_Variations/DIssolve/Creature_BodySkin_Blighted_Master_Dissolve_Var",
            "4af7ab14-69ad-4981-8ce7-019cc0ac652b 00E140 Shaders/Characters/Master_Shaders/DoT_Variations/DIssolve/Creature_BodySkin_Master_Dissolve_VAR",
            "7ea84fa0-0407-4ed7-b23a-ca8e13b23ab3 00E180 Shaders/Characters/Master_Shaders/DoT_Variations/DIssolve/Human_BodySkin_Master_Dissolve_VAR",
            "84080315-2f57-4798-8c5b-8428359e2a4f 00C100 Shaders/Characters/Master_Shaders/DoT_Variations/Dissolve/Human_Eyeball_Master_Dissolve_VAR",
            "b36fbd38-e588-403d-a1a7-415958c7455d 040400 Shaders/Characters/Master_Shaders/DoT_Variations/DIssolve/Human_FacialHair_Master_Dissolve_Var",
            "f6a0c625-03bf-4849-b5c7-4b309f04d4fa 00C180 Shaders/Characters/Master_Shaders/DoT_Variations/DIssolve/Human_Hair_Master_Dissolve_VAR",
            "c247f7f5-2bc3-4f16-8459-c5022b851360 08F180 Shaders/Characters/Master_Shaders/DoT_Variations/DissolveBB/Character_Wardrobe_Master_2Sided_Alpha_DissolveBB_Var",
            "d8b5f9a2-6513-4618-8544-e64d1c3cc347 02C180 Shaders/Characters/Master_Shaders/DoT_Variations/DissolveBB/Character_Wardrobe_Master_Alpha_DissolveBB_Var",
            "8471661b-c767-4869-b4fc-6a7cf67fe346 000A16 Shaders/Characters/Master_Shaders/DoT_Variations/DissolveBB/Character_Wardrobe_Master_DissolveBB_Var",
            "6c425357-acb3-4af6-ac33-01d437cbd7f7 00E180 Shaders/Characters/Master_Shaders/DoT_Variations/DissolveBB/Creature_BodySkin_Blighted_Master_DissolveBB_Var",
            "99283f28-560f-40ad-8d82-9e4450c7bec5 00E140 Shaders/Characters/Master_Shaders/DoT_Variations/DissolveBB/Creature_BodySkin_Master_DissolveBB_Var",
            "2b7c4247-8204-4b1e-b3f0-3fc0260e5208 00E180 Shaders/Characters/Master_Shaders/DoT_Variations/DissolveBB/Human_BodySkin_Master_DissolveBB_Var",
            "762d48c1-097b-4a5d-bc28-2bb78d2a17a5 08F180 Shaders/Characters/Master_Shaders/DoT_Variations/Frozen/Character_Wardrobe_Master_2Sided_Alpha_Frozen_VAR",
            "c9dd75f1-a01a-4440-974c-a8dbd46a035f 02C180 Shaders/Characters/Master_Shaders/DoT_Variations/Frozen/Character_Wardrobe_Master_Alpha_Frozen_VAR",
            "860fb506-faee-4d3d-bda4-84ab6b3efdae 000A16 Shaders/Characters/Master_Shaders/DoT_Variations/Frozen/Character_Wardrobe_Master_Frozen_VAR",
            "1a7c1e37-b7e1-4a0b-9097-42000d9132df 00E180 Shaders/Characters/Master_Shaders/DoT_Variations/Frozen/Creature_BodySkin_Blighted_Master_Frozen_Var",
            "eab29e7d-6e01-4fc9-af77-98cb334c44b2 00E140 Shaders/Characters/Master_Shaders/DoT_Variations/Frozen/Creature_BodySkin_Master_Frozen_VAR",
            "0a9ea223-5703-4d38-bb38-2be8ed101ffa 00E180 Shaders/Characters/Master_Shaders/DoT_Variations/Frozen/Human_BodySkin_Master_Frozen_VAR",
            "a9e6496a-5bf7-4fb9-af37-36dfc47f7cce 08F180 Shaders/Characters/Master_Shaders/DoT_Variations/MasterDoT/Character_Wardrobe_Master_2Sided_Alpha_DoTMaster_VAR",
            "14d03a47-bbcd-44d7-b259-2a5978b3273c 02C180 Shaders/Characters/Master_Shaders/DoT_Variations/MasterDoT/Character_Wardrobe_Master_Alpha_DoTMaster_VAR",
            "9045f701-9294-4010-bf27-a4eb53675ec5 000A16 Shaders/Characters/Master_Shaders/DoT_Variations/MasterDoT/Character_Wardrobe_Master_DoTMaster_VAR",
            "717347f7-5e11-425d-b122-54e5e76dfb3b 00E180 Shaders/Characters/Master_Shaders/DoT_Variations/MasterDoT/Creature_BodySkin_Blighted_Master_DoTMaster_Var",
            "7d9ca812-2b7f-466a-bef7-9c2cec4afec6 00E140 Shaders/Characters/Master_Shaders/DoT_Variations/MasterDoT/Creature_BodySkin_Master_DoTMaster_VAR",
            "0341601c-2daf-494a-b735-77a5a5208392 00E180 Shaders/Characters/Master_Shaders/DoT_Variations/MasterDoT/Human_BodySkin_Master_DoTMaster_VAR",
            "974e1887-a9da-4f98-a698-178b0d2e4d23 08F180 Shaders/Characters/Master_Shaders/DoT_Variations/Petrify/Character_Wardrobe_Master_2Sided_Alpha_Petrify_VAR",
            "61012e57-bbfb-4e7c-9dda-a280f32b980f 02C180 Shaders/Characters/Master_Shaders/DoT_Variations/Petrify/Character_Wardrobe_Master_Alpha_Petrify_VAR",
            "5cc142c7-a0dd-4af6-a33d-53ad4762f1ee 000A16 Shaders/Characters/Master_Shaders/DoT_Variations/Petrify/Character_Wardrobe_Master_Petrify_VAR",
            "d005e7aa-ef12-4562-9770-58c56d720c3f 00E180 Shaders/Characters/Master_Shaders/DoT_Variations/Petrify/Creature_BodySkin_Blighted_Master_Petrify_Var",
            "4577df9b-6d27-4354-ba48-b6bbc2435e34 00E140 Shaders/Characters/Master_Shaders/DoT_Variations/Petrify/Creature_BodySkin_Master_Petrify_VAR",
            "7f9cc540-1914-4f5f-8317-37eca3bf7318 00E180 Shaders/Characters/Master_Shaders/DoT_Variations/Petrify/Human_BodySkin_Master_Petrify_VAR",
            "4c473726-1781-4825-ae8c-88cbf7a51a94 00E180 Shaders/Characters/Master_Shaders/DoT_Variations/UI_Select/Human_BodySkin_Master_Character_Flash",
            "02387546-63be-42a9-a2d6-049291c3f1f4 008100 Shaders/Characters/Master_Shaders/EmissiveBCLR_Master",
            "4345f9fa-1566-4fd9-9d9e-71b76a4328a3 000810 Shaders/Characters/Master_Shaders/EmissiveOnly_Master",
            "cf4b18f0-eee1-497c-9831-14856628f731 00E180 Shaders/Characters/Master_Shaders/Human_BodySkin_Master",
            "5bd0c0b2-5471-41a5-a7b3-17529baa0871 00C180 Shaders/Characters/Master_Shaders/Human_BodySkin_Master_Spirit_Opaque",
            "fac46a95-9c0b-4484-806c-11bc7d04e7c0 008140 Shaders/Characters/Master_Shaders/Human_BodySkin_Master_Swarm",
            "f9a84ae1-72f4-4836-ac72-080060f17f59 004080 Shaders/Characters/Master_Shaders/Human_BodySkin_Master_Veins",
            "125b9852-8ca7-11e5-9fd6-c913911725bf 00C100 Shaders/Characters/Master_Shaders/Human_Eyeball_Master",
            "646643be-46f5-4bc9-8acf-e6fc8913e3cd 00C100 Shaders/Characters/Master_Shaders/Human_Eyeball_Master_Stone",
            "a9b0eeb6-1972-475b-866b-05b501356256 000810 Shaders/Characters/Master_Shaders/Human_Eyeball_Master_Swarm",
            "f1761a16-86a7-4957-804f-a186391ec9b8 008100 Shaders/Characters/Master_Shaders/Human_FaceSkin_Master",
            "d9822d43-0045-47fb-8899-ea4951fc8276 000A14 Shaders/Characters/Master_Shaders/Human_FaceSkin_Master_Simple",
            "52760c5d-a774-497a-a2ce-987c6225a30b 000810 Shaders/Characters/Master_Shaders/Human_FaceSkin_Master_Swarm",
            "e3cca711-5da0-4a67-a82d-cd258e437534 040400 Shaders/Characters/Master_Shaders/Human_FacialHair_Master",
            "24d57c49-2a53-11e5-9e5f-d9ad9429c794 00C180 Shaders/Characters/Master_Shaders/Human_Hair_Master",
            "c138b240-f715-4055-bb8f-05898146479f 00C180 Shaders/Characters/Master_Shaders/Human_Hair_Master_Petrify_VAR",
            "0369f34d-cdac-4d13-9fa7-bde4740007d1 008100 Shaders/Characters/Master_Shaders/Human_Hair_Master_Spirit",
            "37f5ac99-9f5d-40b9-8c03-0b7521a3367c 00C180 Shaders/Characters/Master_Shaders/Human_Hair_Master_Spirit_Dissolve_VAR",
            "909b0bf0-c94a-422c-a935-fd11d33a6094 000812 Shaders/Characters/Master_Shaders/Proxy_Character_Master",
            "c3afc7f8-b845-4129-98ae-6465f6e62639 000004 Shaders/Characters/Master_Shaders/Qunari_Horn_Master",
            "93fd0281-8df9-47f8-81c3-302633907e5d 000A17 Shaders/Characters/Master_Shaders/Weapon_Crystal_Master",
            "e4481302-3675-464a-b0ca-7ec067a5c5d7 000811 Shaders/Characters/Master_Shaders/Weapon_Crystal_Master_2Sided",
            "bac2bba3-f745-40b2-afb5-150f4299d5f5 000100 Shaders/Characters/Master_Shaders/Weapon_Crystal_Master_Alpha",
            "d95b0f85-86f3-4363-a380-ff712b092139 000A15 Shaders/Characters/Master_Shaders/Weapon_Crystal_Master_VFXGlow",
            "fbe71342-68c9-4c39-9f47-d65053f86960 00C1A0 Shaders/Characters/Master_Shaders/Weapon_Master",
            "c9658bef-ceca-49b6-bdc5-b392a757c7e8 00C1A0 Shaders/Characters/Master_Shaders/Weapon_Master_Dissolve_EdgeGlow_VAR",
            "5b060741-ee0b-4cc8-a096-3b3d8e970592 00C1A0 Shaders/Characters/Master_Shaders/Weapon_Master_VFXGlow",
            "f70d7c5b-e639-11e5-96f8-d8b88b479d23 000002 Shaders/Environments/Generic/Shadow_Master",
            "183b368a-c411-4cee-b814-f09cabf25dd9 000012 Shaders/Environments/Master_Shaders/architecture_master",
            "a9f3e229-20fa-4254-b721-50206cfc2cff 000010 Shaders/Environments/Master_Shaders/Blight_Master",
            "40fbeb7c-8452-4a83-88f9-ac7b64237aca 000A10 Shaders/Environments/Master_Shaders/Blight_Master_AnimatedCalcification",
            "a8410b34-0a6c-401f-8c1d-25e3097847d1 008100 Shaders/Environments/Master_Shaders/Blight_Master_AnimatedCalcification_Alpha",
            "38169daa-fc58-4327-b481-1a85d6029414 708100 Shaders/Environments/Master_Shaders/canopy_master",
            "40eee414-dc5a-49ef-88f7-dbde87fdf3c4 000810 Shaders/Environments/Master_Shaders/Cloth_Master",
            "b7bdb64f-f456-47f1-a646-65c2e50c3860 000012 Shaders/Environments/Master_Shaders/Crystal_Master",
            "1bcf5711-945a-4ff6-a352-8f5661940f70 000020 Shaders/Environments/Master_Shaders/Prop_Alpha_Master",
            "4b9a8243-c0fa-4195-aea8-9470e43e5034 000010 Shaders/Environments/Master_Shaders/Prop_Emissive_Master",
            "ed211ba1-71ce-494a-95e3-2a09bc380bc6 000002 Shaders/Environments/Master_Shaders/Prop_Glint_Master",
            "aa073146-c3a7-4b95-b032-aedc214f9273 000010 Shaders/Environments/Master_Shaders/Prop_Glint_Master_Emis_Param",
            "5891480d-16d3-4e23-8e6a-2edde2b398a9 000002 Shaders/Environments/Master_Shaders/Prop_GradientTint_Master",
            "2187592d-cf3d-4634-b8a9-93be751835d6 000002 Shaders/Environments/Master_Shaders/Prop_Master",
            "28b06fac-2b11-11e5-b1fa-835f1c660125 000816 Shaders/Environments/Master_Shaders/Prop_Metal_Master",
            "cde9956b-e654-486f-9f8a-b76e9d218df6 000010 Shaders/Environments/Master_Shaders/Prop_Metal_Master_AnimatedTransition",
            "725481cf-60f5-4980-acf3-28cce307c2db 000810 Shaders/Environments/Master_Shaders/Prop_Metal_Master_VFXGlow",
            "11e0fd7a-62e3-47cb-91cf-9488d8d4501a 710810 Shaders/Environments/Master_Shaders/treetrunk_master",
            "1063defa-ed95-11dd-9d7c-82d7156b3b6e 000A12 Systems/Render/Mesh/DefaultShader",
            "96699620-a887-4e41-ae82-d978a67521b1 000810 Systems/Render/Mesh/ObsoleteShader",
            "83f20e0b-5a79-4eb8-9a89-b543f23498b6 000100 VFX/Cine/crt_q180_420_lvl_showdagger_scene/Shaders/Prop_Metal_Master_blightedmeltingdragon",
        };

        private static Dictionary<Guid, int> s_masks;
        private static Dictionary<Guid, string> s_names;

        private static void Load()
        {
            if (s_masks != null)
            {
                return;
            }

            Dictionary<Guid, int> masks = new Dictionary<Guid, int>();
            Dictionary<Guid, string> names = new Dictionary<Guid, string>();
            foreach (string line in s_shaders)
            {
                string[] parts = line.Split(new[] { ' ' }, 3);
                Guid shader = Guid.Parse(parts[0]);
                masks[shader] = Convert.ToInt32(parts[1], 16);
                names[shader] = parts[2];
            }

            s_names = names;
            s_masks = masks;
        }

        public static bool Knows(Guid shader)
        {
            Load();
            return s_masks.ContainsKey(shader);
        }

        /// <summary>The shader's name in the game, or an empty string for one this list doesn't have.</summary>
        public static string NameOf(Guid shader)
        {
            Load();
            return s_names.TryGetValue(shader, out string name) ? name : "";
        }

        /// <summary>True when the game draws this shader with this depth-only layout somewhere.</summary>
        public static bool Ships(Guid shader, string layout)
        {
            Load();
            int index = Array.IndexOf(s_layouts, layout);
            return index >= 0 && s_masks.TryGetValue(shader, out int mask) && (mask & (1 << index)) != 0;
        }

        /// <summary>True when every depth copy the game gives this shader carries texture coordinates.</summary>
        public static bool NeedsTexCoords(Guid shader)
        {
            Load();
            if (!s_masks.TryGetValue(shader, out int mask))
            {
                return false;
            }

            for (int i = 0; i < s_layouts.Length; i++)
            {
                if ((mask & (1 << i)) != 0 && !s_layouts[i].Contains("TexCoord0/"))
                {
                    return false;
                }
            }
            return mask != 0;
        }
    }
}
