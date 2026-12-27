using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Reflection.Emit;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

namespace ONIPreviewHelper
{
    public static partial class Entry
    {
        const BindingFlags ALL = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;
        static readonly object s_lock = new object();

        static Assembly s_asmCs;
        static Assembly s_asmFp;
        static Assembly s_asmCore;
        static Assembly s_asmMoonoEngine;
        static bool s_isHeadlessWorker;
        static string s_headlessGameDir;
        static Dictionary<string, string> s_headlessPo;
        static readonly object s_poLock = new object();

        static Type s_tWorld;
        static FieldInfo s_fWorldInst;
        static Type s_tGrid;
        static FieldInfo s_fGridW, s_fGridH, s_fGridC, s_fGridWm, s_fGridHm, s_fGridCellSize, s_fGridHalfCellSize;
        static FieldInfo s_fGridElemIdx, s_fGridMass, s_fGridTemp, s_fGridDisIdx, s_fGridDisCnt;
        static MethodInfo s_mGridGetElemIdx, s_mGridGetMass, s_mGridGetTemp, s_mGridGetDisIdx, s_mGridGetDisCnt;
        static PropertyInfo s_pAppIsFocused;
        static Type s_tSelectTool, s_tCellSelObj;
        static FieldInfo s_fSelectToolInst, s_fSelectSelected, s_fSelectCell, s_fCsoSelectedCell, s_fCsoMouseCell, s_fKInputDevToolFocus;
        static MethodInfo s_mSelectGetSelectedCell;
        static int s_lastTargetCell = -1;
        static MethodInfo s_mGridIsValidCell, s_mGridPosToCell;
        static Type s_tGridSettings;
        static MethodInfo s_mGridReset;
        static Type s_tSettingsCache;
        static FieldInfo s_fScWorlds, s_fScClusters;
        static MethodInfo s_mScGetClusterData, s_mScGetRandomTraits, s_mScGetWorldData;
        static Type s_tTemplateCache;
        static MethodInfo s_mTcInit;
        static PropertyInfo s_pTcInitted;
        static FieldInfo s_fTcInitted;
        static Type s_tWorldGen;
        static FieldInfo s_fWgVoidElem, s_fWgVacuumElem, s_fWgIsStarting;
        static MethodInfo s_mWgLoadSettingsInternal, s_mWgSetupDefaultElems;
        static Type s_tDlcManager;
        static MethodInfo s_mDlcIsContentSettingEnabled;
        static FieldInfo s_fDlcSubscribedCache;
        static Type s_tKPlayerPrefs;
        static MethodInfo s_mKppGetInstance;
        static PropertyInfo s_pKppInts;
        static ConstructorInfo s_cWg4;
        static MethodInfo s_mWgSetSize, s_mWgSetPos, s_mWgSetHiddenY, s_mWgInitialise, s_mWgGenOffline, s_mWgFinalizeStart, s_mWgRenderOffline, s_mWgGetClusterLocation;
        static PropertyInfo s_pWgData, s_pWgSettings;
        static Type s_tBestFit;
        static MethodInfo s_mBestFitWorlds;
        static Type s_tClusterGen, s_tAxialI, s_tWorldPlacement;
        static ConstructorInfo s_cClusterGen;
        static MethodInfo s_mClusterInitializeWorlds, s_mClusterAssignLocations, s_mClusterGetLayout;
        static FieldInfo s_fClusterWorlds, s_fClusterPoiLocations, s_fClusterPoiPlacements, s_fClusterNumRings;
        static FieldInfo s_fAxialQ, s_fAxialR;
        static FieldInfo s_fWpWorld, s_fWpX, s_fWpY, s_fWpStart;
        static Type s_tElementLoader;
        static FieldInfo s_fElements;
        static Type s_tSimData;
        static Type s_tVector2I;
        static ConstructorInfo s_cVector2I;
        static FieldInfo s_fV2ix, s_fV2iy;
        static Type s_tGeyserGenericConfig;
        static MethodInfo s_mGeyserGenConfigs;
        static Type s_tStrings, s_tStringEntry;
        static MethodInfo s_mStringsTryGet;
        static FieldInfo s_fStringEntryVal;
        static Type s_tKRandom;
        static ConstructorInfo s_cKRandomInt;
        static MethodInfo s_mKRandomNext2, s_mKRandomNextDbl;

        // Extended preview / geyser / mixing reflection
        static Type s_tGeyserCfg, s_tGeyserInstCfg, s_tGeyserType;
        static MethodInfo s_mGcFindType;
        static FieldInfo s_fGcPresetType, s_fGcPresetMin, s_fGcPresetMax, s_fGcTypesList;
        static FieldInfo s_fGicTypeId, s_fGicRateRoll, s_fGicIterLenRoll, s_fGicIterPctRoll, s_fGicYearLenRoll, s_fGicYearPctRoll;
        static MethodInfo s_mGicInit, s_mGicGetAvg, s_mGicGetEmit, s_mGicGetTemp, s_mGicGetOnDur, s_mGicGetIterLen, s_mGicGetYearOnDur, s_mGicGetYearLen, s_mGicGetType;
        static FieldInfo s_fGtId, s_fGtIdHash, s_fGtMinRate, s_fGtMaxRate, s_fGtMinYearPct, s_fGtMaxYearPct;
        static FieldInfo s_fGtMinIterLen, s_fGtMaxIterLen, s_fGtMinIterPct, s_fGtMaxIterPct, s_fGtMinYearLen, s_fGtMaxYearLen;
        static Type s_tCgs;
        static FieldInfo s_fCgsInstance;
        static MethodInfo s_mCgsGetStoryCode, s_mCgsParseStoryCode, s_mCgsGetMixCode, s_mCgsParseMixCode, s_mCgsGetOtherCode, s_mCgsGetStories, s_mCgsGetActiveWorldMix;
        static Type s_tWorldgenMixing, s_tMutatedLayout;
        static MethodInfo s_mDoWorldMixing;
        static Type s_tAssets, s_tTag, s_tHashedString;
        static MethodInfo s_mAssetsGetPrefab;
        static ConstructorInfo s_cTagStr;
        static Type s_tKCrashReporter, s_tDebug;
        static FieldInfo s_fKcrIgnoreAll, s_fDebugLoggingDisabled;

        // FASTPOI & ModifyLayoutTags reflection & caches
        static MethodInfo s_mWgGenLayout, s_mWgDrawWorldBorder, s_mWgPlaceTemplateSpawners, s_mTsDoesCellMatchFilters, s_mTagSetAdd, s_mTagSetRemove;
        static FieldInfo s_fWgMyRandom, s_fWgPoiBounds, s_fWgClaimedPoiCells, s_fNodeTags;
        static PropertyInfo s_pModRuleFilter, s_pModRuleAddTags, s_pModRuleRemoveTags;
        static readonly Dictionary<string, object> s_tagObjCache = new Dictionary<string, object>(StringComparer.Ordinal);
        static Type s_tTemplateSpawning, s_tTemplateSpawner, s_tSeededRandom, s_tTemplateContainer, s_tPrefab;
        static MethodInfo s_mTsDetermineTemplates, s_mSimDataInit;
        static ConstructorInfo s_cSeededRandomInt;
        static FieldInfo s_fTspPos, s_fTspContainer, s_fElemIdx, s_fSimDataCells;
        static PropertyInfo s_pTcBuildings, s_pTcOtherEntities, s_pTcPickupables;
        static PropertyInfo s_pPrefabId, s_pPrefabX, s_pPrefabY;
        static object s_cachedSimData;
        static int s_cachedSimDataCells;

        // Biome rasterizer reflection cache
        static bool s_rasterInit;
        static FieldInfo s_fWgOverworldCells, s_fPolyVerts, s_fVec2X, s_fVec2Y;
        static PropertyInfo s_pTcPoly, s_pTcNode, s_pNodeType, s_pSubZoneType, s_pPolyBounds, s_pRectXMax, s_pRectYMax;
        static MethodInfo s_mWgsHasSubworld, s_mWgsGetSubWorld;

        // Cached geyser pool per normalized activeDlcCsv
        sealed class CachedGeyserPool
        {
            public List<GeyserPoolEntry> GenericPool;
            public Dictionary<string, GeyserPoolEntry> AllByPrefab;
            public Dictionary<string, GeyserPoolEntry> AllByRaw;
        }
        static readonly Dictionary<string, CachedGeyserPool> s_geyserPoolCache =
            new Dictionary<string, CachedGeyserPool>(StringComparer.OrdinalIgnoreCase);

        // In-save cheat reflection (only resolved inside ExecMainThread / TickMainThread)
        static bool s_inSaveResolved;
        static Type s_tComponents, s_tStudyable, s_tModifiers, s_tAmounts, s_tAttrLevels, s_tTraits;
        static Type s_tAttrMod, s_tPopFX, s_tPlayerCtrl, s_tSimMessages, s_tSaveLoader, s_tUnityObj, s_tSimHashes;
        static FieldInfo s_fCompLiveMinions, s_fCompGeysers, s_fCompPickupables, s_fCompEquipment;
        static FieldInfo s_fCompBrains, s_fCompRobots, s_fCompAssignableItems;
        static FieldInfo s_fGeyserStudyable;
        static FieldInfo s_fStudyStudied, s_fStudyMarked, s_fModAmounts, s_fModAttrs;
        static FieldInfo s_fTraitList, s_fTraitsIds, s_fTraitPositive, s_fAttrModDesc, s_fTraitDesc, s_fDbTraits;
        static FieldInfo s_fTraitOnAdd, s_fTraitDisabledChores, s_fTraitShouldSave;
        static FieldInfo s_fPopInst, s_fPopReady, s_fPopSpritePlus, s_fPcInst;
        static PropertyInfo s_pSaveLoaderInst;
        static Type s_tImmigration;
        static FieldInfo s_fImmigrationInst, s_fTimeBeforeSpawn;
        static PropertyInfo s_pImmigrationInst, s_pTimeBeforeSpawn;
        static Type s_tGame, s_tConduitFlow, s_tConduitContents, s_tSaveGame;
        static PropertyInfo s_pGameInstance;
        static FieldInfo s_fGameInstance, s_fGasConduitFlow, s_fLiquidConduitFlow, s_fGasConduitSys, s_fLiquidConduitSys, s_fGridObjects, s_fGridWorldIdx;
        static FieldInfo s_fGameDebugWasUsed, s_fSaveSandboxEnabled, s_fSaveGameInstance;
        static MethodInfo s_mObjectLayerGetItem, s_mSysGetConnections;
        static Type s_tObjectLayer;
        static object s_layerBuilding, s_layerFoundation, s_layerMinion, s_layerCritter, s_layerPlant;
        static FieldInfo s_fConduitSoaInfo, s_fConduitContentsEmpty, s_fConduitContentsElement, s_fSoaCells;
        static PropertyInfo s_pConduitContentsMass;
        static MethodInfo s_mSoaGetConduit, s_mFlowGetContents, s_mFlowSetContents, s_mFlowHasConduit;
        static MethodInfo s_mSaveGetPath, s_mStudyCancel, s_mStudyRefresh, s_mStudyTrigger;
        static MethodInfo s_mGetComponent, s_mAmountsGet, s_mAmtGetMax, s_mAmtSetVal;
        static FieldInfo s_fAmtInstValue;
        static MethodInfo s_mAttrsGet, s_mAttrInstAdd, s_mAttrInstRemove, s_mAttrLevelGet, s_mAttrLevelSet;
        static FieldInfo s_fAttrInstMods, s_fAttrLevelVal;
        static MethodInfo s_mTraitsRemove, s_mTraitsAdd, s_mTraitsHasStr, s_mTraitGetName, s_mTraitGetTooltip;
        static MethodInfo s_mDbGet, s_mResTryGet, s_mPcGetCursor, s_mPopSpawnFx, s_mSimReplaceElem, s_mUnityFindObjects;
        static Type s_tDb, s_tDupStats;
        static ConstructorInfo s_cAttrMod6;
        static object s_simVacuumEnum;
        static Type s_tVec3;

        // In-save Geyser editor reflection
        static Type s_tGeyser, s_tKPrefabId, s_tKSelectable, s_tClusterMgr, s_tCamCtrl, s_tClusterGridEntity;
        static FieldInfo s_fGeyserConfig, s_fCamCtrlInst, s_fClusterMgrInst, s_fWorldName, s_fWorldOverrideName, s_fWorldId, s_fPrefabTag;
        static MethodInfo s_mGeyserUpdateMod, s_mGeyserRefreshMeter, s_mGeyserGenName, s_mKSelectGetName;
        static MethodInfo s_mClusterGetWorld, s_mClusterSetActiveWorld, s_mWorldGetOffset, s_mKMonoTrigger;
        static MethodInfo s_mCamSetTargetPos, s_mUtilKInst2, s_mUtilKDest1, s_mGoGetComp, s_mGoSetActive, s_mGetMyWorldId;
        static PropertyInfo s_pTagName, s_pCompTransform, s_pGoTransform, s_pCgeName, s_pWorldIsModuleInterior;
        static PropertyInfo s_pPickupStorage, s_pPickupWasAbsorbed, s_pPickupPrimaryElem, s_pPickupCachedCell, s_pPickupPreventAbsorb;
        static FieldInfo s_fPickupAbsorbable, s_fPeElementId;
        static PropertyInfo s_pPeElement, s_pPeMass, s_pPeDiseaseIdx;
        static MethodInfo s_mPickupTryAbsorb;
        static PropertyInfo s_pSoaNumEntries, s_pClusterWorldContainers;
        static Type s_tPickupable, s_tPrimaryElem, s_tEquipment;
        static MethodInfo s_mTrGetPos;
        static ConstructorInfo s_cVec3F3;
        static List<FieldInfo> s_geyserMemoizerFields;

        // 喷泉实时状态（GeyserTooltip）与相机查询反射
        static PropertyInfo s_pCamTargetPos, s_pCamOrthoSize, s_pCamAspect;
        static FieldInfo s_fVec3X, s_fVec3Y, s_fVec3Z;
        static FieldInfo s_fCamBaseCamera;
        static PropertyInfo s_pClusterActiveWorldId;
        static MethodInfo s_mGeyserLifeTime, s_mGeyserLifeTimeD;

        // M1-③：移民候选重抽与打印舱方案（ImmigrantScreen / MinionSelectScreen / CharacterContainer / SkillGroups / MinionResume / DLC3）
        static Type s_tImmigrantScreen, s_tMinionSelectScreen, s_tCharSelCtrl, s_tKScreen;
        static Type s_tCharContainer, s_tCareContainer, s_tCarePkgInfo, s_tMinionStartingStats, s_tMinionResume;
        static Type s_tMinionConfig, s_tBionicMinionConfig;
        static Type s_tChoreConsumer, s_tChoreGroup, s_tStateMachineComp, s_tEffects, s_tEffect, s_tKAnimCtrlBase;
        static Type s_tMgmtMenuUi, s_tSkillMinionWidget, s_tCrewJobsScreen, s_tDetailsScreen, s_tMinionPersPanel;
        static FieldInfo s_fImmigrantScreenInst, s_fCscContainers, s_fCharStats, s_fCareInfo;
        static FieldInfo s_fCareInfoId, s_fCareInfoQty;
        static FieldInfo s_fMssName, s_fMssPersonality, s_fMssTraits, s_fMssStressTrait, s_fMssJoyTrait;
        static FieldInfo s_fMssStartingLevels, s_fMssSkillAptitudes, s_fMssIsValid, s_fPersonalityModel;
        static FieldInfo s_fDbSkillGroups, s_fSgId, s_fSgName, s_fSgIdHash, s_fSgAllowApt, s_fSgRelevantAttrs;
        static FieldInfo s_fMrAptBySg, s_fMrAptByRg, s_fMinionCfgModel, s_fBionicCfgModel, s_fBionicDefTraits;
        static FieldInfo s_fImmigAvail, s_fDlc3Id, s_fHsHash, s_fDbEffects, s_fSmcStateMachines;
        static FieldInfo s_fMgmtMenuInst, s_fMgmtMenuSkillsScreen, s_fSkillsScreenDirty, s_fSkillsScreenRows;
        static FieldInfo s_fCrewJobsInst, s_fCrewJobsDirty, s_fDetailsInst;
        static PropertyInfo s_pCscIsStarter, s_pImmigAvail, s_pGoActiveInHierarchy;
        static PropertyInfo s_pChoreChoreType, s_pChoreTypeGroups, s_pDetailsTarget;
        static MethodInfo s_mKScreenIsActive, s_mCharSetMinion, s_mCareReshuffle, s_mUnityDestroy1;
        static MethodInfo s_mMrSetAptitude, s_mMrUpdateMorale, s_mMrUpdateExpectations, s_mMrUngrantSkill;
        static MethodInfo s_mGameIsDlcActive, s_mDlcIsContentActive, s_mImmigAvail;
        static MethodInfo s_mCcSetPermittedByTraits, s_mDriverGetCurChore, s_mSmcGetSmi, s_mSmiStopSm;
        static MethodInfo s_mEffectsRemoveImmunity, s_mEffectsSetTryGet, s_mAssetsGetAnim, s_mKAnimRemoveOverrides;
        static MethodInfo s_mSkillsScreenRefreshAll, s_mSmwRefresh, s_mCrewJobsRefresh, s_mDetailsRefresh, s_mMppRefresh;
        static ConstructorInfo s_cMinionStats5, s_cHashedStringStr;
        static readonly Dictionary<int, object> s_stagedImmigrants = new Dictionary<int, object>();
        static readonly HashSet<int> s_autoAppliedBatches = new HashSet<int>();
        static int s_stagedScreenHash;
        static bool s_wasImmigrantScreenOpen;
        static readonly Dictionary<string, string> s_componentTraitFallback = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            { "Snorer", "Snorer" },
            { "Flatulence", "Flatulence" },
            { "Narcolepsy", "Narcolepsy" },
            { "Stinky", "Stinky" },
            { "Liam", "Stinky" },
            { "Chatty", "Chatty" },
            { "EarlyBird", "EarlyBird" },
            { "NightOwl", "NightOwl" },
            { "Meteorphile", "Meteorphile" },
            { "Claustrophobic", "Claustrophobic" },
            { "PrefersWarmer", "PrefersWarmer" },
            { "PrefersColder", "PrefersColder" },
            { "SensitiveFeet", "SensitiveFeet" },
            { "Fashionable", "Fashionable" },
            { "Climacophobic", "Climacophobic" },
            { "SolitarySleeper", "SolitarySleeper" },
            { "Workaholic", "Workaholic" },
            { "Thriver", "Thriver" },
            { "Loner", "Loner" },
            { "StarryEyed", "StarryEyed" },
            { "GlowStick", "GlowStick" },
            { "RadiationEater", "RadiationEater" },
            { "Minnow", "MinnowSwimmer" }
        };

        // M2-①：物流与补给（禁止人力运送 NoManualDelivery + 高效补给 EfficientSupply v2）
        static FieldInfo s_fCompBuildingCompletes, s_fGcpInstance, s_fGcpFetchMap;
        static Type s_tChore, s_tStdChoreBase, s_tFetchChore, s_tChoreType, s_tChorePreconds;
        static Type s_tChorePrecondInst, s_tChorePrecond, s_tPrioritySetting, s_tChoreDriver;
        static Type s_tSolidTransferArm, s_tOperational, s_tStorage, s_tManualDelivery, s_tFetchList2;
        static MethodInfo s_mGoGetComponents, s_mKPrefabHasTag, s_mCpcGetInstance;
        static MethodInfo s_mChoreGetId, s_mChoreGetType, s_mChoreGetDriver, s_mChoreGetPriMod;
        static MethodInfo s_mChoreSetPriMod, s_mChoreAddPrecond, s_mChoreCancel, s_mDriverStopChore;
        static MethodInfo s_mFetchGetDest, s_mFetchGetAmt, s_mFetchGetOrigAmt;
        static MethodInfo s_mArmIsReachable, s_mOpIsOperational, s_mStorageCap, s_mStorageMass, s_mStorageGetAvailTag;
        static MethodInfo s_mStorageRemaining, s_mStorageStore5, s_mStorageAddOre, s_mStorageAddLiquid, s_mStorageAddGasChunk;
        static MethodInfo s_mMdMassStored, s_mMdUpdateDeliveryState, s_mMdAbortDelivery, s_mFlIsComplete, s_mUnityGetInstId;
        static MethodInfo s_mPickupTake, s_mPickupUnreservedAmt, s_mElemFindByTag, s_mElemHasTag, s_mTagMgrProperName;
        static PropertyInfo s_pCompGameObject, s_pPickupIsEntombed;
        static FieldInfo s_fCpcDoesntHaveTag, s_fChoreMasterPri, s_fChorePreconds, s_fChorePrecondsDirty;
        static FieldInfo s_fCpiCond, s_fCpiData, s_fCpId, s_fPriClass, s_fPriValue, s_fResId, s_fFetchTagsHash;
        static FieldInfo s_fArmOp, s_fArmStorage, s_fArmRange, s_fArmCarryWeight, s_fArmTurnRate;
        static FieldInfo s_fMdStorage, s_fMdReqTag, s_fMdForbiddenTags, s_fMdCapacity, s_fMdRefillMass, s_fMdMinMass;
        static FieldInfo s_fMdRoundInt, s_fMdFillToCap, s_fMdPaused, s_fMdUserPaused, s_fMdFetchList, s_fMdOperational, s_fCpcInstField;
        static FieldInfo s_fStorageCapKg, s_fStorageAllowRemoval, s_fPickupCleaningUp, s_fPickupKPrefabId;
        static FieldInfo s_fElemLowTemp, s_fElemHighTemp, s_fAttrModValue;
        static FieldInfo s_fArrRefElems, s_fArrRefSize;
        static MethodInfo s_mArrRefCount, s_mArrRefItem;
        static Type s_tConstructable;
        static PropertyInfo s_pAttrModValue;
        static ConstructorInfo s_cPriSetting;
        static object s_tagBaseMinion, s_precondDoesntHaveTag, s_topPriorityEnumVal, s_basicPriorityEnumVal;
        static bool s_tagMgrProperNameHasStripArg;

        // ==================== 复制人保护（Duplicant Protection）常量与状态 ====================
        const int PROT_HUNGER_POWER = 1;
        const int PROT_STAMINA = 2;
        const int PROT_BLADDER_GUNK = 4;
        const int PROT_BREATH = 8;
        const int PROT_HP_RAD = 16;
        const int PROT_ANTI_ENTOMB = 32;
        const int PROT_ANTI_DROWN = 64;
        const int PROT_ANTI_TRAPPED = 128;
        const int PROT_ANTI_HAZARD = 2048;
        const int PROT_RESCUE_ALL = PROT_ANTI_ENTOMB | PROT_ANTI_DROWN | PROT_ANTI_TRAPPED | PROT_ANTI_HAZARD;
        const int PROT_ALL = PROT_HUNGER_POWER | PROT_STAMINA | PROT_BLADDER_GUNK | PROT_BREATH | PROT_HP_RAD | PROT_RESCUE_ALL;

        static bool s_protReflTried;
        static MethodInfo s_mAmtGetValue;
        static MethodInfo s_mGridIsSolidCell, s_mGridIsLiquid, s_mGridIsGas, s_mGridIsSubstantialLiquid;
        static MethodInfo s_mGridIsValidCellInWorld, s_mGridCellAbove, s_mGridCellBelow, s_mGridGetCellDistance;
        static MethodInfo s_mGridPosToCellComp, s_mGridCellToPosCBC;
        static MethodInfo s_mGridFoundationItem, s_mGridHasLadderItem, s_mGridHasPoleItem, s_mGridHasDoorItem, s_mGridDupeImpassableItem;
        static FieldInfo s_fGridFoundation, s_fGridHasLadder, s_fGridHasPole, s_fGridHasDoor, s_fGridDupeImpassable, s_fGridElements;
        static object s_sceneLayerMove, s_navTypeFloor, s_simOxygenEnum;
        static PropertyInfo s_pElemIsGas, s_pElemIsLiquid;
        static object s_tagDead, s_tagStored, s_tagStoredPrivate, s_tagInTransitTube, s_tagMinionSelectPreview;
        static object s_tagEntombed, s_tagIncapacitated, s_tagSuffocatingIncap, s_tagBreathable;
        static Type s_tSmc, s_tFallSmi, s_tSuffSmi, s_tScaldSmi, s_tHealth, s_tNavigator, s_tSuitEquipper;
        static Type s_tBionicO2Smi, s_tBionicBatSmi;
        static MethodInfo s_mSmcGetSmiType, s_mSmcGetAllSmi, s_mSmiGetCurrentState;
        static FieldInfo s_fFallSafeCells;
        static MethodInfo s_mFallMoveToCell, s_mFallTeleportInWorld, s_mFallIsValidNavCell, s_mFallTryEntombedEscape;
        static MethodInfo s_mSuffIsSuffocating, s_mSuffCanBreath, s_mSuffHasSuffocated;
        static MethodInfo s_mScaldIsScalding, s_mScaldIsScolding, s_mScaldResetAvg;
        static MethodInfo s_mHealthIsIncap, s_mHealthIsDefeated, s_mHealthOnRecover;
        static PropertyInfo s_pHealthHitPoints, s_pHealthMaxHitPoints;
        static MethodInfo s_mNavStop, s_mNavUpdateProbe, s_mNavCanReachCell, s_mNavSetCurrentNavType;
        static MethodInfo s_mSuitIsWearingAirtight;
        static PropertyInfo s_pBionicO2Empty, s_pBionicO2Pct, s_pBionicO2Space;
        static MethodInfo s_mBionicO2AddGas;
        static PropertyInfo s_pBionicBatOnline, s_pBionicBatCharge;
        static MethodInfo s_mBionicBatDebugAddCharge;
        static MethodInfo s_mTransformExtSetPos;
        static FieldInfo s_fCompTelepads, s_fCompWarpReceivers, s_fCompRocketStations, s_fCompNormalBeds;

        static object s_protLastGameObj;
        static readonly Dictionary<int, List<int>> s_dupeSafeHistory = new Dictionary<int, List<int>>();
        static readonly Dictionary<int, int> s_dupeEntombDoorTicks = new Dictionary<int, int>();
        static readonly Dictionary<int, int> s_dupeTrappedTicks = new Dictionary<int, int>();
        static readonly Dictionary<int, double> s_dupeRescueCooldown = new Dictionary<int, double>();
        static readonly Dictionary<int, List<int>> s_worldAnchorsCache = new Dictionary<int, List<int>>();
        static int s_worldAnchorsTick;
        static int s_protSaveReadyTicks;
        static int s_rescueTotal;
        static string s_rescueLastMsg = "";
        static readonly Dictionary<string, string> s_tagDisplayCache = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        static bool s_noManualEnabled;
        static bool s_noManualSweeperOnly = true;
        static bool s_noManualProtectUrgent = true;
        static bool s_noManualCancelActive = true;
        static bool s_noManualBlockAll;
        static readonly HashSet<string> s_noManualBlocked = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        static readonly HashSet<string> s_noManualWhitelist = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        static readonly HashSet<string> s_urgentChoreTypes = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "BuildFetch", "RepairFetch", "DoctorFetch", "FetchCritical", "DeliverFood", "FoodFetch"
        };
        static readonly HashSet<string> s_effIgnoredUrgentChoreTypes = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "StorageFetch", "BuildFetch", "RepairFetch", "Transport",
            "EquipmentFetch", "CreatureFetch", "PowerTinker", "FarmTinker", "MachineTinker"
        };
        static readonly HashSet<string> s_effCriticalChoreTypes = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "PowerFetch", "LifeSupportFetch", "DoctorFetch", "DeliverFood", "FoodFetch", "RanchingFetch", "FarmFetch", "FetchCritical"
        };
        static readonly HashSet<string> s_effCriticalPrefabs = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "Generator", "WoodGasGenerator", "MineralDeoxidizer", "AlgaeHabitat", "WaterPurifier",
            "RustDeoxidizer", "SublimationStation", "Outhouse", "WashBasin", "WashSink",
            "OxyliteRefinery", "CreatureFeeder", "FishFeeder", "EggIncubator",
            "CookingStation", "GourmetCookingStation", "MicrobeMusher", "Apothecary",
            "PlanterBox", "FarmTile", "HydroponicFarm"
        };
        static readonly HashSet<string> s_effSafeSourceContainers = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "StorageLocker", "StorageLockerSmart", "RationBox", "Refrigerator", "SolidConduitOutbox", "ObjectDispenser"
        };
        static readonly List<string> s_noManualEvents = new List<string>();
        static readonly HashSet<int> s_noManualBlockedChoreIds = new HashSet<int>();
        static int s_nmStatBlockedChores, s_nmStatCanceledDupes, s_nmStatWhitelistSkipped, s_nmStatOperationalArms;

        sealed class SavedDeliveryState
        {
            public object Component;
            public string PrefabId;
            public int StorageId;
            public float OrigCapacity;
            public float OrigRefill;
            public float OrigMinMass;
            public bool OrigFillToCap;
            public bool UnitMode;
        }
        sealed class SavedStorageCapState
        {
            public object Component;
            public float OrigCapKg;
        }
        sealed class SavedArmState
        {
            public object Component;
            public object Storage;
            public int OrigRange;
            public float OrigCarryWeight;
            public float OrigTurnRate;
            public float OrigStorageCap;
        }
        sealed class SavedPriorityModState
        {
            public object Chore;
            public int OrigPriorityMod;
            public object OrigMasterPriority;
            public int BoostedPriLevel;
            public bool CurrentlyBoosted;
        }
        sealed class RadarSnapshotRow
        {
            public string PrefabId;
            public string DisplayName;
            public string MaterialName;
            public float StoredKg;
            public float CapacityKg;
            public int Pct;
            public int CellX;
            public int CellY;
            public string StatusText;
            public int MdInstId;
            public bool Paused;
        }
        static bool s_effSupplyEnabled;
        static string s_effPreset = "fast";
        static int s_effCapMult = 2;
        static int s_effRefillPct = 25;
        static bool s_effFillFull = true;
        static int s_effCarryBonusKg = 800;
        static int s_effArmRangeBonus = 2;
        static int s_effArmWeightMult = 2;
        static int s_effArmSpeedPct = 150;
        static bool s_effUrgentBoost = true;
        static int s_effUrgentPct = 20;
        static int s_effUrgentPri = 9;
        static bool s_effUrgentCriticalOnly;
        static bool s_effMergeDup = true;
        static int s_effMagicMode; // 0=off, 1=teleport real stock, 2=teleport+spawn element
        static readonly HashSet<string> s_effExcluded = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        static readonly Dictionary<int, SavedDeliveryState> s_origDeliveryParams = new Dictionary<int, SavedDeliveryState>();
        static readonly Dictionary<int, SavedStorageCapState> s_origStorageCaps = new Dictionary<int, SavedStorageCapState>();
        static readonly Dictionary<int, SavedArmState> s_origArmParams = new Dictionary<int, SavedArmState>();
        static readonly Dictionary<int, SavedPriorityModState> s_effPriorityStates = new Dictionary<int, SavedPriorityModState>();
        static readonly Dictionary<int, int> s_effMergeCooldownTick = new Dictionary<int, int>();
        static readonly Dictionary<int, int> s_effMagicCooldownTick = new Dictionary<int, int>();
        static readonly List<string> s_effEvents = new List<string>();
        static readonly List<RadarSnapshotRow> s_effRadar = new List<RadarSnapshotRow>();
        static int s_effStatTunedMachines, s_effStatBoostedChores, s_effStatMergedTotal;
        static int s_effStatBoostedArms, s_effStatCarryDupes, s_effStatMagicRefills;

        // 统一接管游戏左上角速度条（暂停 / 1x / 2x / 3x）与 Space / Tab 同步
        static bool s_scsReflInit;
        static Type s_tScs;
        static MethodInfo s_mScsGetInst, s_mScsGetPaused, s_mScsGetSpeed, s_mScsSetSpeed, s_mScsOnChanged;
        static MethodInfo s_mScsTogglePause, s_mScsTogglePauseNoArg, s_mScsPlaySound;
        static FieldInfo s_fScsNorm, s_fScsFast, s_fScsUltra, s_fScsSlowBtn, s_fScsMedBtn, s_fScsFastBtn;
        static FieldInfo s_fScsSpeed, s_fScsPauseCount;
        static Type s_tPauseScreen;
        static bool s_customSlotsEnabled;
        static float s_customPauseSpeed = 0f;
        static float s_customSlot0Speed = 1f;
        static float s_customSlot1Speed = 2f;
        static float s_customSlot2Speed = 3f;
        static PropertyInfo s_pTimeScale;
        static object s_hookedScsInst;
        static int s_lastKnownSpeedSlot = -1;
        static bool s_suppressScsBtnHook;
        static bool s_trainerSpeedOverride;
        static float s_trainerTargetSpeed = 1f;
        static int s_trainerTargetSlot = -1;
        static float s_savedSlotPrevVal = -1f;
        static float s_origNormSpd = 1f, s_origFastSpd = 2f, s_origUltraSpd = 3f;

        // M2-②：只读覆盖层与增强信息卡（BetterInfoCards / GasOverlay / MapOverlay / AutomationOverlay）
        static Type s_tGameObject, s_tComponent;
        static FieldInfo s_fGridHeight, s_fGridVisible, s_fGridLightCount, s_fGridRadiation, s_fGridRevealed;
        static Func<int, ushort> s_fnGridElemIdx;
        static Func<int, float> s_fnGridMass, s_fnGridTemp, s_fnGridRad;
        static Func<int, bool> s_fnGridRev;
        static object s_layerPickupables, s_layerLogicWire, s_layerLogicGate;
        static PropertyInfo s_pWorldSize;
        static FieldInfo s_fElemId, s_fElemState, s_fElemSub, s_fSubColour, s_fColR, s_fColG, s_fColB;
        static MethodInfo s_mElemGetName, s_mDiseaseGetName;
        static FieldInfo s_fDbDiseases, s_fStorageItems;
        static Type s_tEnergyConsumer, s_tGenerator, s_tBattery, s_tLogicWire, s_tILogicSender, s_tILogicReceiver;
        static MethodInfo s_mEcWattsNeeded, s_mEcWattsUsed, s_mEcIsPowered;
        static MethodInfo s_mGenRating, s_mGenJoules, s_mGenCap;
        static MethodInfo s_mBatJoules, s_mBatCap, s_mBatPct;
        static FieldInfo s_fGameLogicSys, s_fGameLogicMgr, s_fNetId, s_fLcnWireGroups, s_fLcnOverloadedWire, s_fLwMaxBitDepth;
        static MethodInfo s_mLcmGetNetForCell, s_mSysGetNetworks, s_mLcnOutVal, s_mLcnWireCount, s_mLcnSenders, s_mLcnReceivers, s_mLcnBitsUsed;
        static MethodInfo s_mLwGetNetCell, s_mSenderCell, s_mSenderVal, s_mReceiverCell;

        // 房间维度（只读）：Game.roomProber → GetCavityForCell(cell) → CavityInfo.room → Room.GetProperName()
        static FieldInfo s_fGameRoomProber, s_fCavRoom;
        static MethodInfo s_mRpGetCavityForCell, s_mRoomGetProperName;
        static PropertyInfo s_pCavNumCells;

        // 殖民地状态（只读）：GameClock.Instance → GetCycle() / GetCurrentCycleAsPercentage()
        static Type s_tGameClock;
        static FieldInfo s_fGameClockInstance;
        static MethodInfo s_mGameClockGetCycle, s_mGameClockCyclePct;

        // 显示模式检测/无边框全屏切换（仅主线程 ExecMainThread 调用）
        static Type s_tScreen, s_tFullScreenMode;
        static PropertyInfo s_pScreenFullScreenMode, s_pScreenWidth, s_pScreenHeight;

        static string s_lastGenError;
        static Delegate s_progressCb;
        static Delegate s_errorCb;
        static Action<Array, ushort[], short[]> s_extractCells;
        static Action<Array, ushort> s_fillCellElemIdx;

        static readonly float[] s_quantileSteps = new float[]
        {
            0.05f, 0.15f, 0.25f, 0.35f, 0.45f, 0.55f, 0.65f, 0.75f, 0.85f, 0.95f
        };

        static readonly string[] s_dupeAttrIds = new string[]
        {
            "Construction", "Digging", "Machinery", "Athletics", "Learning",
            "Cooking", "Caring", "Strength", "Art", "Botanist", "Ranching", "SpaceNavigation"
        };

        static readonly string[] s_workAttrIds = new string[]
        {
            "Construction", "Digging", "Machinery", "Athletics"
        };

        sealed class CellUndoEntry
        {
            public int Cell;
            public int ElementHash;
            public float Mass;
            public float Temperature;
            public byte DiseaseIdx;
            public int DiseaseCount;
        }

        sealed class ConduitUndoEntry
        {
            public object Flow;
            public object Conduit;
            public object Contents;
            public int Cell;
        }

        sealed class UndoBatch
        {
            public string Label;
            public List<CellUndoEntry> Cells = new List<CellUndoEntry>();
            public List<ConduitUndoEntry> Conduits = new List<ConduitUndoEntry>();
            public List<object> SpawnedObjects = new List<object>();
        }

        static readonly List<UndoBatch> s_undoStack = new List<UndoBatch>();
        const int UNDO_LIMIT = 50;

        static void LogLastError(object errInfoObj)
        {
            if (errInfoObj == null) return;
            try
            {
                Type t = errInfoObj.GetType();
                FieldInfo fd = t.GetField("errorDesc", ALL);
                FieldInfo fe = t.GetField("exception", ALL);
                string desc = fd != null ? (fd.GetValue(errInfoObj) as string) : null;
                Exception ex = fe != null ? (fe.GetValue(errInfoObj) as Exception) : null;
                if (!string.IsNullOrEmpty(desc)) s_lastGenError = desc;
                else if (ex != null) s_lastGenError = ex.Message;
            }
            catch { }
        }

        static bool InitAssemblies(out string err)
        {
            err = null;
            if (s_asmCs != null && s_asmFp != null && s_asmCore != null) return true;
            Assembly[] asms = AppDomain.CurrentDomain.GetAssemblies();
            for (int i = 0; i < asms.Length; i++)
            {
                string n = asms[i].GetName().Name;
                if (string.Equals(n, "Assembly-CSharp", StringComparison.OrdinalIgnoreCase)) s_asmCs = asms[i];
                else if (string.Equals(n, "Assembly-CSharp-firstpass", StringComparison.OrdinalIgnoreCase)) s_asmFp = asms[i];
                else if (string.Equals(n, "UnityEngine.CoreModule", StringComparison.OrdinalIgnoreCase)) s_asmCore = asms[i];
                else if (string.Equals(n, "OniMoono.UnityEngine", StringComparison.OrdinalIgnoreCase)) s_asmMoonoEngine = asms[i];
            }
            if (s_asmCore == null && s_asmMoonoEngine != null)
                s_asmCore = s_asmMoonoEngine;
            if (s_asmCs == null || s_asmFp == null || s_asmCore == null)
            {
                err = "missing-game-assemblies";
                return false;
            }
            return true;
        }

        static bool InitReflection(out string err)
        {
            if (s_tWorld != null && s_mWgRenderOffline != null && s_extractCells != null)
            {
                err = null;
                return true;
            }
            if (!InitAssemblies(out err)) return false;

            try
            {
                s_tWorld = s_asmCs.GetType("World", true);
                s_fWorldInst = s_tWorld.GetField("<Instance>k__BackingField", ALL);

                s_tGrid = s_asmCs.GetType("Grid", true);
                s_fGridW = s_tGrid.GetField("WidthInCells", ALL);
                s_fGridH = s_tGrid.GetField("HeightInCells", ALL);
                s_fGridC = s_tGrid.GetField("CellCount", ALL);
                s_fGridWm = s_tGrid.GetField("WidthInMeters", ALL);
                s_fGridHm = s_tGrid.GetField("HeightInMeters", ALL);
                s_fGridCellSize = s_tGrid.GetField("CellSizeInMeters", ALL);
                s_fGridHalfCellSize = s_tGrid.GetField("HalfCellSizeInMeters", ALL);

                s_tGridSettings = s_asmCs.GetType("GridSettings", true);
                s_mGridReset = s_tGridSettings.GetMethod("Reset", ALL, null, new Type[] { typeof(int), typeof(int) }, null);

                s_tSettingsCache = s_asmFp.GetType("ProcGen.SettingsCache", true);
                s_fScWorlds = s_tSettingsCache.GetField("worlds", ALL);
                s_fScClusters = s_tSettingsCache.GetField("clusterLayouts", ALL);
                s_mScGetRandomTraits = s_tSettingsCache.GetMethod("GetRandomTraits", ALL);

                Type tClusterLayouts = s_asmFp.GetType("ProcGen.ClusterLayouts", true);
                s_mScGetClusterData = tClusterLayouts.GetMethod("GetClusterData", ALL, null, new Type[] { typeof(string) }, null);

                Type tWorlds = s_asmFp.GetType("ProcGen.Worlds", true);
                s_mScGetWorldData = tWorlds.GetMethod("GetWorldData", ALL, null, new Type[] { typeof(string) }, null);

                s_tTemplateCache = s_asmCs.GetType("TemplateCache", true);
                s_mTcInit = s_tTemplateCache.GetMethod("Init", ALL);
                s_pTcInitted = s_tTemplateCache.GetProperty("Initted", ALL);
                s_fTcInitted = s_tTemplateCache.GetField("<Initted>k__BackingField", ALL);

                s_tWorldGen = s_asmCs.GetType("ProcGenGame.WorldGen", true);
                s_fWgVoidElem = s_tWorldGen.GetField("voidElement", ALL);
                s_fWgVacuumElem = s_tWorldGen.GetField("vacuumElement", ALL);
                s_fWgIsStarting = s_tWorldGen.GetField("isStartingWorld", ALL);
                s_mWgLoadSettingsInternal = s_tWorldGen.GetMethod("LoadSettings_Internal", ALL, null, new Type[] { typeof(bool), typeof(bool) }, null);
                s_mWgSetupDefaultElems = s_tWorldGen.GetMethod("SetupDefaultElements", ALL);
                s_tDlcManager = s_asmFp.GetType("DlcManager", true);
                s_mDlcIsContentSettingEnabled = s_tDlcManager.GetMethod("IsContentSettingEnabled", ALL, null, new Type[] { typeof(string) }, null);
                s_fDlcSubscribedCache = s_tDlcManager.GetField("dlcSubscribedCache", ALL);
                s_tKPlayerPrefs = s_asmFp.GetType("KPlayerPrefs", false);
                if (s_tKPlayerPrefs != null)
                {
                    s_mKppGetInstance = s_tKPlayerPrefs.GetMethod("get_instance", ALL, null, Type.EmptyTypes, null);
                    s_pKppInts = s_tKPlayerPrefs.GetProperty("ints", ALL);
                }
                s_cWg4 = s_tWorldGen.GetConstructor(ALL, null, new Type[] { typeof(string), typeof(List<string>), typeof(List<string>), typeof(bool) }, null);
                s_mWgSetSize = s_tWorldGen.GetMethod("SetWorldSize", ALL, null, new Type[] { typeof(int), typeof(int) }, null);
                s_mWgSetHiddenY = s_tWorldGen.GetMethod("SetHiddenYOffset", ALL, null, new Type[] { typeof(int) }, null);
                s_mWgInitialise = s_tWorldGen.GetMethod("Initialise", ALL);
                s_mWgGenOffline = s_tWorldGen.GetMethod("GenerateOffline", ALL);
                s_mWgFinalizeStart = s_tWorldGen.GetMethod("FinalizeStartLocation", ALL);
                s_mWgRenderOffline = s_tWorldGen.GetMethod("RenderOffline", ALL);
                s_mWgGetClusterLocation = s_tWorldGen.GetMethod("GetClusterLocation", ALL, null, Type.EmptyTypes, null);
                s_pWgData = s_tWorldGen.GetProperty("data", ALL);
                s_pWgSettings = s_tWorldGen.GetProperty("Settings", ALL);

                s_tBestFit = s_asmCs.GetType("BestFit", true);
                s_mBestFitWorlds = s_tBestFit.GetMethod("BestFitWorlds", ALL);

                s_tClusterGen = s_asmCs.GetType("ProcGenGame.Cluster", false);
                if (s_tClusterGen != null)
                {
                    s_cClusterGen = s_tClusterGen.GetConstructor(ALL, null,
                        new Type[] { typeof(string), typeof(int), typeof(List<string>), typeof(bool), typeof(bool), typeof(bool) }, null);
                    s_mClusterInitializeWorlds = s_tClusterGen.GetMethod("InitializeWorlds", ALL, null, new Type[] { typeof(bool), typeof(bool) }, null);
                    s_mClusterAssignLocations = s_tClusterGen.GetMethod("AssignClusterLocations", ALL, null, Type.EmptyTypes, null);
                    s_mClusterGetLayout = s_tClusterGen.GetMethod("get_clusterLayout", ALL, null, Type.EmptyTypes, null);
                    s_fClusterWorlds = s_tClusterGen.GetField("worlds", ALL);
                    s_fClusterPoiLocations = s_tClusterGen.GetField("poiLocations", ALL);
                    s_fClusterPoiPlacements = s_tClusterGen.GetField("poiPlacements", ALL);
                    s_fClusterNumRings = s_tClusterGen.GetField("numRings", ALL);
                }
                s_tAxialI = s_asmFp.GetType("AxialI", false);
                if (s_tAxialI != null)
                {
                    s_fAxialQ = s_tAxialI.GetField("q", ALL);
                    s_fAxialR = s_tAxialI.GetField("r", ALL);
                }
                s_tWorldPlacement = s_asmFp.GetType("ProcGen.WorldPlacement", false);
                if (s_tWorldPlacement != null)
                {
                    s_fWpWorld = s_tWorldPlacement.GetField("<world>k__BackingField", ALL);
                    s_fWpX = s_tWorldPlacement.GetField("<x>k__BackingField", ALL);
                    s_fWpY = s_tWorldPlacement.GetField("<y>k__BackingField", ALL);
                    s_fWpStart = s_tWorldPlacement.GetField("<startWorld>k__BackingField", ALL);
                }

                s_tElementLoader = s_asmCs.GetType("ElementLoader", true);
                s_fElements = s_tElementLoader.GetField("elements", ALL);
                Type tElement = s_asmCs.GetType("Element", true);
                s_fElemIdx = tElement.GetField("idx", ALL);

                s_tSimData = s_asmCs.GetType("ProcGenGame.WorldgenSimData", true);
                s_fSimDataCells = s_tSimData.GetField("cells", ALL);

                s_tVector2I = s_asmFp.GetType("Vector2I", true);
                s_cVector2I = s_tVector2I.GetConstructor(ALL, null, new Type[] { typeof(int), typeof(int) }, null);
                s_fV2ix = s_tVector2I.GetField("x", ALL);
                s_fV2iy = s_tVector2I.GetField("y", ALL);
                s_mWgSetPos = s_tWorldGen.GetMethod("SetPosition", ALL, null, new Type[] { s_tVector2I }, null);

                s_tGeyserGenericConfig = s_asmCs.GetType("GeyserGenericConfig", true);
                s_mGeyserGenConfigs = s_tGeyserGenericConfig.GetMethod("GenerateConfigs", ALL);

                s_tStrings = s_asmFp.GetType("Strings", true);
                s_tStringEntry = s_asmFp.GetType("StringEntry", true);
                s_fStringEntryVal = s_tStringEntry.GetField("String", ALL);
                s_mStringsTryGet = s_tStrings.GetMethod("TryGet", ALL, null, new Type[] { typeof(string), s_tStringEntry.MakeByRefType() }, null);

                s_tKRandom = s_asmFp.GetType("KRandom", true);
                s_cKRandomInt = s_tKRandom.GetConstructor(ALL, null, new Type[] { typeof(int) }, null);
                s_mKRandomNext2 = s_tKRandom.GetMethod("Next", ALL, null, new Type[] { typeof(int), typeof(int) }, null);
                s_mKRandomNextDbl = s_tKRandom.GetMethod("NextDouble", ALL, null, Type.EmptyTypes, null);

                // Optional / extended types for Geyser yield stats, Mixing, Story, Prefabs
                s_tGeyserCfg = s_asmCs.GetType("GeyserConfigurator", false);
                if (s_tGeyserCfg != null)
                {
                    s_fGcPresetType = s_tGeyserCfg.GetField("presetType", ALL);
                    s_fGcPresetMin = s_tGeyserCfg.GetField("presetMin", ALL);
                    s_fGcPresetMax = s_tGeyserCfg.GetField("presetMax", ALL);
                    s_fGcTypesList = s_tGeyserCfg.GetField("geyserTypes", ALL);
                    s_tHashedString = s_asmFp.GetType("HashedString", false);
                    if (s_tHashedString != null)
                        s_mGcFindType = s_tGeyserCfg.GetMethod("FindType", ALL, null, new Type[] { s_tHashedString }, null);
                    s_tGeyserInstCfg = s_tGeyserCfg.GetNestedType("GeyserInstanceConfiguration", ALL);
                    s_tGeyserType = s_tGeyserCfg.GetNestedType("GeyserType", ALL);
                    if (s_tGeyserInstCfg != null)
                    {
                        s_fGicTypeId = s_tGeyserInstCfg.GetField("typeId", ALL);
                        s_fGicRateRoll = s_tGeyserInstCfg.GetField("rateRoll", ALL);
                        s_fGicIterLenRoll = s_tGeyserInstCfg.GetField("iterationLengthRoll", ALL);
                        s_fGicIterPctRoll = s_tGeyserInstCfg.GetField("iterationPercentRoll", ALL);
                        s_fGicYearLenRoll = s_tGeyserInstCfg.GetField("yearLengthRoll", ALL);
                        s_fGicYearPctRoll = s_tGeyserInstCfg.GetField("yearPercentRoll", ALL);
                        s_mGicInit = s_tGeyserInstCfg.GetMethod("Init", ALL, null, new Type[] { typeof(bool) }, null);
                        s_mGicGetAvg = s_tGeyserInstCfg.GetMethod("GetAverageEmission", ALL);
                        s_mGicGetEmit = s_tGeyserInstCfg.GetMethod("GetEmitRate", ALL);
                        s_mGicGetTemp = s_tGeyserInstCfg.GetMethod("GetTemperature", ALL);
                        s_mGicGetOnDur = s_tGeyserInstCfg.GetMethod("GetOnDuration", ALL);
                        s_mGicGetIterLen = s_tGeyserInstCfg.GetMethod("GetIterationLength", ALL);
                        s_mGicGetYearOnDur = s_tGeyserInstCfg.GetMethod("GetYearOnDuration", ALL);
                        s_mGicGetYearLen = s_tGeyserInstCfg.GetMethod("GetYearLength", ALL);
                        s_mGicGetType = s_tGeyserInstCfg.GetMethod("get_geyserType", ALL);
                    }
                    if (s_tGeyserType != null)
                    {
                        s_fGtId = s_tGeyserType.GetField("id", ALL);
                        s_fGtIdHash = s_tGeyserType.GetField("idHash", ALL);
                        s_fGtMinRate = s_tGeyserType.GetField("minRatePerCycle", ALL);
                        s_fGtMaxRate = s_tGeyserType.GetField("maxRatePerCycle", ALL);
                        s_fGtMinYearPct = s_tGeyserType.GetField("minYearPercent", ALL);
                        s_fGtMaxYearPct = s_tGeyserType.GetField("maxYearPercent", ALL);
                        s_fGtMinIterLen = s_tGeyserType.GetField("minIterationLength", ALL);
                        s_fGtMaxIterLen = s_tGeyserType.GetField("maxIterationLength", ALL);
                        s_fGtMinIterPct = s_tGeyserType.GetField("minIterationPercent", ALL);
                        s_fGtMaxIterPct = s_tGeyserType.GetField("maxIterationPercent", ALL);
                        s_fGtMinYearLen = s_tGeyserType.GetField("minYearLength", ALL);
                        s_fGtMaxYearLen = s_tGeyserType.GetField("maxYearLength", ALL);
                    }
                }

                s_tCgs = s_asmCs.GetType("CustomGameSettings", false);
                if (s_tCgs != null)
                {
                    s_fCgsInstance = s_tCgs.GetField("instance", ALL);
                    s_mCgsGetStoryCode = s_tCgs.GetMethod("GetStoryTraitSettingsCode", ALL);
                    s_mCgsParseStoryCode = s_tCgs.GetMethod("ParseAndApplyStoryTraitSettingsCode", ALL, null, new Type[] { typeof(string) }, null);
                    s_mCgsGetMixCode = s_tCgs.GetMethod("GetMixingSettingsCode", ALL);
                    s_mCgsParseMixCode = s_tCgs.GetMethod("ParseAndApplyMixingSettingsCode", ALL, null, new Type[] { typeof(string) }, null);
                    s_mCgsGetOtherCode = s_tCgs.GetMethod("GetOtherSettingsCode", ALL);
                    s_mCgsGetStories = s_tCgs.GetMethod("GetCurrentStories", ALL);
                    s_mCgsGetActiveWorldMix = s_tCgs.GetMethod("GetActiveWorldMixingSettings", ALL);
                }

                s_tWorldgenMixing = s_asmCs.GetType("ProcGenGame.WorldgenMixing", false);
                s_tMutatedLayout = s_asmFp.GetType("ProcGen.MutatedClusterLayout", false);
                if (s_tWorldgenMixing != null)
                    s_mDoWorldMixing = s_tWorldgenMixing.GetMethod("DoWorldMixing", ALL);

                s_tAssets = s_asmCs.GetType("Assets", false);
                s_tTag = s_asmFp.GetType("Tag", false);
                if (s_tAssets != null && s_tTag != null)
                {
                    s_cTagStr = s_tTag.GetConstructor(ALL, null, new Type[] { typeof(string) }, null);
                    s_mAssetsGetPrefab = s_tAssets.GetMethod("GetPrefab", ALL, null, new Type[] { s_tTag }, null);
                }

                s_tKCrashReporter = s_asmCs.GetType("KCrashReporter", false);
                if (s_tKCrashReporter != null)
                    s_fKcrIgnoreAll = s_tKCrashReporter.GetField("ignoreAll", ALL);
                s_tDebug = s_asmFp.GetType("Debug", false);
                if (s_tDebug != null)
                    s_fDebugLoggingDisabled = s_tDebug.GetField("s_loggingDisabled", ALL);

                // FASTPOI & ModifyLayoutTags optional reflection members
                s_mWgGenLayout = s_tWorldGen.GetMethod("GenerateLayout", ALL);
                s_mWgDrawWorldBorder = s_tWorldGen.GetMethod("DrawWorldBorder", ALL);
                s_mWgPlaceTemplateSpawners = s_tWorldGen.GetMethod("PlaceTemplateSpawners", ALL);
                s_fWgMyRandom = s_tWorldGen.GetField("myRandom", ALL);
                s_fWgPoiBounds = s_tWorldGen.GetField("POIBounds", ALL);
                s_fWgClaimedPoiCells = s_tWorldGen.GetField("claimedPOICells", ALL);
                s_tTemplateSpawning = s_asmCs.GetType("ProcGenGame.TemplateSpawning", false);
                if (s_tTemplateSpawning != null)
                {
                    s_mTsDetermineTemplates = s_tTemplateSpawning.GetMethod("DetermineTemplatesForWorld", ALL);
                    s_mTsDoesCellMatchFilters = s_tTemplateSpawning.GetMethod("DoesCellMatchFilters", ALL);
                }
                Type tTerrainCell = s_asmCs.GetType("ProcGenGame.TerrainCell", false);
                if (tTerrainCell != null)
                {
                    s_pTcNode = tTerrainCell.GetProperty("node", ALL);
                    if (s_pTcNode != null)
                        s_fNodeTags = s_pTcNode.PropertyType.GetField("tags", ALL);
                }
                Type tTagSet = s_asmFp.GetType("TagSet", false);
                if (tTagSet != null && s_tTag != null)
                {
                    s_mTagSetAdd = tTagSet.GetMethod("Add", ALL, null, new Type[] { s_tTag }, null);
                    s_mTagSetRemove = tTagSet.GetMethod("Remove", ALL, null, new Type[] { s_tTag }, null);
                }
                Type tModRule = s_asmFp.GetType("ProcGen.World+ModifyLayoutTagsRule", false)
                    ?? s_asmFp.GetType("ModifyLayoutTagsRule", false);
                if (tModRule != null)
                {
                    s_pModRuleFilter = tModRule.GetProperty("allowedCellsFilter", ALL);
                    s_pModRuleAddTags = tModRule.GetProperty("addTags", ALL);
                    s_pModRuleRemoveTags = tModRule.GetProperty("removeTags", ALL);
                }
                s_tTemplateSpawner = s_asmCs.GetType("ProcGenGame.TemplateSpawning+TemplateSpawner", false);
                if (s_tTemplateSpawner != null)
                {
                    s_fTspPos = s_tTemplateSpawner.GetField("position", ALL);
                    s_fTspContainer = s_tTemplateSpawner.GetField("container", ALL);
                }
                s_tSeededRandom = s_asmFp.GetType("SeededRandom", false);
                if (s_tSeededRandom != null)
                    s_cSeededRandomInt = s_tSeededRandom.GetConstructor(ALL, null, new Type[] { typeof(int) }, null);
                s_mSimDataInit = s_tSimData.GetMethod("Init", ALL, null, new Type[] { typeof(int) }, null);

                s_tTemplateContainer = s_asmCs.GetType("TemplateContainer", false);
                if (s_tTemplateContainer != null)
                {
                    s_pTcBuildings = s_tTemplateContainer.GetProperty("buildings", ALL);
                    s_pTcOtherEntities = s_tTemplateContainer.GetProperty("otherEntities", ALL);
                    s_pTcPickupables = s_tTemplateContainer.GetProperty("pickupables", ALL);
                }
                s_tPrefab = s_asmCs.GetType("TemplateClasses.Prefab", false);
                if (s_tPrefab != null)
                {
                    s_pPrefabId = s_tPrefab.GetProperty("id", ALL);
                    s_pPrefabX = s_tPrefab.GetProperty("location_x", ALL);
                    s_pPrefabY = s_tPrefab.GetProperty("location_y", ALL);
                }

                if (s_progressCb == null)
                {
                    Type cbType = s_asmCs.GetType("ProcGenGame.WorldGen+OfflineCallbackFunction", true);
                    MethodInfo invoke = cbType.GetMethod("Invoke");
                    ParameterInfo[] ps = invoke.GetParameters();
                    Type[] ptypes = new Type[ps.Length];
                    for (int i = 0; i < ps.Length; i++) ptypes[i] = ps[i].ParameterType;
                    DynamicMethod dmProg = new DynamicMethod("ONI_ProgCb", invoke.ReturnType, ptypes, typeof(Entry).Module, true);
                    ILGenerator il = dmProg.GetILGenerator();
                    il.Emit(OpCodes.Ldc_I4_1);
                    il.Emit(OpCodes.Ret);
                    s_progressCb = dmProg.CreateDelegate(cbType);
                }

                if (s_errorCb == null)
                {
                    Type errInfoType = s_asmCs.GetType("OfflineWorldGen+ErrorInfo", true);
                    Type actType = typeof(Action<>).MakeGenericType(errInfoType);
                    DynamicMethod dmErr = new DynamicMethod("ONI_ErrCb", typeof(void), new Type[] { errInfoType }, typeof(Entry).Module, true);
                    ILGenerator il = dmErr.GetILGenerator();
                    il.Emit(OpCodes.Ldarg_0);
                    if (errInfoType.IsValueType) il.Emit(OpCodes.Box, errInfoType);
                    il.Emit(OpCodes.Call, typeof(Entry).GetMethod("LogLastError", BindingFlags.NonPublic | BindingFlags.Static));
                    il.Emit(OpCodes.Ret);
                    s_errorCb = dmErr.CreateDelegate(actType);
                }

                if (s_extractCells == null)
                {
                    Type simCellType = s_asmCs.GetType("Sim+Cell", true);
                    FieldInfo fElemIdx = simCellType.GetField("elementIdx", ALL);
                    FieldInfo fTemp = simCellType.GetField("temperature", ALL);

                    DynamicMethod dmExt = new DynamicMethod(
                        "ONI_ExtractCells",
                        typeof(void),
                        new Type[] { typeof(Array), typeof(ushort[]), typeof(short[]) },
                        typeof(Entry).Module,
                        true);
                    ILGenerator il = dmExt.GetILGenerator();
                    LocalBuilder lCells = il.DeclareLocal(simCellType.MakeArrayType());
                    LocalBuilder lIdx = il.DeclareLocal(typeof(int));
                    LocalBuilder lLen = il.DeclareLocal(typeof(int));
                    LocalBuilder lCelRef = il.DeclareLocal(simCellType.MakeByRefType());
                    LocalBuilder lTemp = il.DeclareLocal(typeof(int));
                    Label loopCond = il.DefineLabel();
                    Label loopBody = il.DefineLabel();
                    Label clampLowOk = il.DefineLabel();
                    Label clampHighOk = il.DefineLabel();

                    il.Emit(OpCodes.Ldarg_0);
                    il.Emit(OpCodes.Castclass, simCellType.MakeArrayType());
                    il.Emit(OpCodes.Stloc, lCells);

                    il.Emit(OpCodes.Ldarg_1);
                    il.Emit(OpCodes.Ldlen);
                    il.Emit(OpCodes.Conv_I4);
                    il.Emit(OpCodes.Stloc, lLen);

                    il.Emit(OpCodes.Ldc_I4_0);
                    il.Emit(OpCodes.Stloc, lIdx);
                    il.Emit(OpCodes.Br, loopCond);

                    il.MarkLabel(loopBody);
                    il.Emit(OpCodes.Ldloc, lCells);
                    il.Emit(OpCodes.Ldloc, lIdx);
                    il.Emit(OpCodes.Ldelema, simCellType);
                    il.Emit(OpCodes.Stloc, lCelRef);

                    il.Emit(OpCodes.Ldarg_1);
                    il.Emit(OpCodes.Ldloc, lIdx);
                    il.Emit(OpCodes.Ldloc, lCelRef);
                    il.Emit(OpCodes.Ldfld, fElemIdx);
                    il.Emit(OpCodes.Stelem_I2);

                    il.Emit(OpCodes.Ldloc, lCelRef);
                    il.Emit(OpCodes.Ldfld, fTemp);
                    il.Emit(OpCodes.Ldc_R4, 273.15f);
                    il.Emit(OpCodes.Sub);
                    il.Emit(OpCodes.Ldc_R4, 10.0f);
                    il.Emit(OpCodes.Mul);
                    il.Emit(OpCodes.Conv_I4);
                    il.Emit(OpCodes.Stloc, lTemp);

                    il.Emit(OpCodes.Ldloc, lTemp);
                    il.Emit(OpCodes.Ldc_I4, -2730);
                    il.Emit(OpCodes.Bge_S, clampLowOk);
                    il.Emit(OpCodes.Ldc_I4, -2730);
                    il.Emit(OpCodes.Stloc, lTemp);
                    il.MarkLabel(clampLowOk);

                    il.Emit(OpCodes.Ldloc, lTemp);
                    il.Emit(OpCodes.Ldc_I4, 30000);
                    il.Emit(OpCodes.Ble_S, clampHighOk);
                    il.Emit(OpCodes.Ldc_I4, 30000);
                    il.Emit(OpCodes.Stloc, lTemp);
                    il.MarkLabel(clampHighOk);

                    il.Emit(OpCodes.Ldarg_2);
                    il.Emit(OpCodes.Ldloc, lIdx);
                    il.Emit(OpCodes.Ldloc, lTemp);
                    il.Emit(OpCodes.Conv_I2);
                    il.Emit(OpCodes.Stelem_I2);

                    il.Emit(OpCodes.Ldloc, lIdx);
                    il.Emit(OpCodes.Ldc_I4_1);
                    il.Emit(OpCodes.Add);
                    il.Emit(OpCodes.Stloc, lIdx);

                    il.MarkLabel(loopCond);
                    il.Emit(OpCodes.Ldloc, lIdx);
                    il.Emit(OpCodes.Ldloc, lLen);
                    il.Emit(OpCodes.Blt, loopBody);

                    il.Emit(OpCodes.Ret);
                    s_extractCells = (Action<Array, ushort[], short[]>)dmExt.CreateDelegate(typeof(Action<Array, ushort[], short[]>));

                    DynamicMethod dmFill = new DynamicMethod(
                        "ONI_FillCellElemIdx",
                        typeof(void),
                        new Type[] { typeof(Array), typeof(ushort) },
                        typeof(Entry).Module,
                        true);
                    ILGenerator ilf = dmFill.GetILGenerator();
                    LocalBuilder lfCells = ilf.DeclareLocal(simCellType.MakeArrayType());
                    LocalBuilder lfIdx = ilf.DeclareLocal(typeof(int));
                    LocalBuilder lfLen = ilf.DeclareLocal(typeof(int));
                    Label fCond = ilf.DefineLabel();
                    Label fBody = ilf.DefineLabel();

                    ilf.Emit(OpCodes.Ldarg_0);
                    ilf.Emit(OpCodes.Castclass, simCellType.MakeArrayType());
                    ilf.Emit(OpCodes.Stloc, lfCells);

                    ilf.Emit(OpCodes.Ldloc, lfCells);
                    ilf.Emit(OpCodes.Ldlen);
                    ilf.Emit(OpCodes.Conv_I4);
                    ilf.Emit(OpCodes.Stloc, lfLen);

                    ilf.Emit(OpCodes.Ldc_I4_0);
                    ilf.Emit(OpCodes.Stloc, lfIdx);
                    ilf.Emit(OpCodes.Br, fCond);

                    ilf.MarkLabel(fBody);
                    ilf.Emit(OpCodes.Ldloc, lfCells);
                    ilf.Emit(OpCodes.Ldloc, lfIdx);
                    ilf.Emit(OpCodes.Ldelema, simCellType);
                    ilf.Emit(OpCodes.Ldarg_1);
                    ilf.Emit(OpCodes.Stfld, fElemIdx);

                    ilf.Emit(OpCodes.Ldloc, lfIdx);
                    ilf.Emit(OpCodes.Ldc_I4_1);
                    ilf.Emit(OpCodes.Add);
                    ilf.Emit(OpCodes.Stloc, lfIdx);

                    ilf.MarkLabel(fCond);
                    ilf.Emit(OpCodes.Ldloc, lfIdx);
                    ilf.Emit(OpCodes.Ldloc, lfLen);
                    ilf.Emit(OpCodes.Blt, fBody);

                    ilf.Emit(OpCodes.Ret);
                    s_fillCellElemIdx = (Action<Array, ushort>)dmFill.CreateDelegate(typeof(Action<Array, ushort>));
                }

                return true;
            }
            catch (Exception e)
            {
                err = "reflect-init:" + e.GetType().Name + ":" + e.Message;
                return false;
            }
        }

        // ==================== Menu Commands (Main Menu ONLY) ====================

        public static string ExecMenuThread(string cmd)
        {
            lock (s_lock)
            {
                try
                {
                    string err;
                    if (!InitReflection(out err)) return "ERR " + err;
                    if (s_fWorldInst != null && s_fWorldInst.GetValue(null) != null)
                        return "ERR in-save";

                    string clean = (cmd ?? "").Trim();
                    if (string.Equals(clean, "GETGAMECFG", StringComparison.OrdinalIgnoreCase))
                    {
                        if (s_tCgs == null) return "ERR no-cgs";
                        object cgs = GetCustomGameSettingsInstance();
                        if (cgs == null) return "ERR no-cgs-inst";
                        string otherCode = s_mCgsGetOtherCode != null ? (s_mCgsGetOtherCode.Invoke(cgs, null) as string ?? "") : "";
                        string storyCode = s_mCgsGetStoryCode != null ? (s_mCgsGetStoryCode.Invoke(cgs, null) as string ?? "") : "";
                        string mixingCode = s_mCgsGetMixCode != null ? (s_mCgsGetMixCode.Invoke(cgs, null) as string ?? "") : "";
                        List<string> stories = new List<string>();
                        if (s_mCgsGetStories != null)
                        {
                            IEnumerable st = s_mCgsGetStories.Invoke(cgs, null) as IEnumerable;
                            if (st != null)
                            {
                                object storiesDb = null;
                                MethodInfo mGetStory = null;
                                try
                                {
                                    Type tDb = s_asmCs.GetType("Db", false);
                                    MethodInfo mDbGet = tDb != null ? tDb.GetMethod("Get", ALL) : null;
                                    object db = mDbGet != null ? mDbGet.Invoke(null, null) : null;
                                    FieldInfo fStories = (db != null && tDb != null) ? tDb.GetField("Stories", ALL) : null;
                                    storiesDb = fStories != null ? fStories.GetValue(db) : null;
                                    if (storiesDb != null)
                                        mGetStory = storiesDb.GetType().GetMethod("Get", ALL, null, new Type[] { typeof(string) }, null);
                                }
                                catch { }

                                foreach (object o in st)
                                {
                                    string id = o as string;
                                    if (string.IsNullOrEmpty(id)) continue;
                                    string resolved = null;
                                    if (storiesDb != null && mGetStory != null)
                                    {
                                        try
                                        {
                                            object stObj = mGetStory.Invoke(storiesDb, new object[] { id });
                                            if (stObj != null)
                                                resolved = stObj.GetType().GetField("worldgenStoryTraitKey", ALL).GetValue(stObj) as string;
                                        }
                                        catch { }
                                    }
                                    if (string.IsNullOrEmpty(resolved))
                                        resolved = NormalizeStoryTraitKey(id);
                                    if (!string.IsNullOrEmpty(resolved)) stories.Add(resolved);
                                }
                            }
                        }
                        return "OK otherCode=" + otherCode + "|storyCode=" + storyCode + "|mixingCode=" + mixingCode + "|stories=" + string.Join(",", stories.ToArray());
                    }
                    if (string.Equals(clean, "GETDLCS", StringComparison.OrdinalIgnoreCase))
                    {
                        if (s_mDlcIsContentSettingEnabled == null) return "ERR no-dlc-api";
                        string[] ids = { "EXPANSION1_ID", "DLC2_ID", "DLC3_ID", "DLC4_ID", "DLC5_ID", "COSMETIC1_ID", "COSMETIC2_ID" };
                        string[] values = new string[ids.Length];
                        for (int i = 0; i < ids.Length; i++)
                            values[i] = ids[i] + "=" + (Convert.ToBoolean(s_mDlcIsContentSettingEnabled.Invoke(null, new object[] { ids[i] })) ? "1" : "0");
                        return "OK " + string.Join("|", values);
                    }
                    if (clean.StartsWith("GETWORKERDATA", StringComparison.OrdinalIgnoreCase))
                    {
                        string path = clean.Length > 13 ? clean.Substring(13).Trim() : "";
                        return ExportWorkerDataCatalog(path);
                    }
                    if (clean.StartsWith("TECHGRAPH", StringComparison.OrdinalIgnoreCase))
                    {
                        string path = clean.Length > 9 ? clean.Substring(9).Trim() : "";
                        return CmdTechGraph(path);
                    }
                    if (clean.StartsWith("TECHICONS", StringComparison.OrdinalIgnoreCase))
                    {
                        string path = clean.Length > 9 ? clean.Substring(9).Trim() : "";
                        return CmdTechIcons(path);
                    }
                    if (string.Equals(clean, "SKILLGROUPS", StringComparison.OrdinalIgnoreCase))
                    {
                        if (!InitInSaveReflection()) return "ERR init-catalog";
                        return CmdSkillGroups();
                    }
                    if (string.Equals(clean, "TRAITCATALOG", StringComparison.OrdinalIgnoreCase))
                    {
                        if (!InitInSaveReflection()) return "ERR init-catalog";
                        return CmdTraitCatalog();
                    }
                    if (string.Equals(clean, "TRAITRULES", StringComparison.OrdinalIgnoreCase))
                    {
                        if (!InitInSaveReflection()) return "ERR init-catalog";
                        return CmdTraitRules();
                    }
                    return "ERR unknown-menu-cmd";
                }
                catch (Exception e)
                {
                    return "ERR exc:" + e.Message;
                }
            }
        }

        static object GetCustomGameSettingsInstance()
        {
            if (s_tCgs == null) return null;
            MethodInfo m = s_tCgs.GetMethod("get_Instance", ALL);
            object inst = m != null ? m.Invoke(null, null) : null;
            if (inst == null && s_fCgsInstance != null) inst = s_fCgsInstance.GetValue(null);
            return inst;
        }

        // ==================== Map Preview Generator (Main Menu ONLY) ====================

        struct SavedPlacementState
        {
            public string WorldPath;
            public int X, Y, W, H;
            public bool StartWorld;
        }

        sealed class GeyserPoolEntry
        {
            public string PrefabId;
            public string RawId;
            public string LocalizedName;
            public object GeyserTypeObj;
        }

        sealed class PoiOut
        {
            public string PrefabId;
            public string Category;
            public string DisplayName;
            public int X;
            public int Y;
            public byte IsRandomGeyser;
            // v2 geyser stats
            public byte HasGeyserStats;
            public float AvgYieldGps;
            public float EruptRateGps;
            public float OutputTempC;
            public float EruptSec;
            public float IdleSec;
            public float ActiveCycles;
            public float DormantCycles;
            public byte Grade;
            public float Percentile;
        }

        public static string GeneratePreview(string args)
        {
            if (string.IsNullOrEmpty(args)) return "ERR bad-args";
            string[] parts = args.Split('|');
            if (parts.Length < 6) return "ERR bad-args-count";

            if (parts.Length >= 9 && string.Equals(parts[5].Trim(), "BATCHPOI", StringComparison.OrdinalIgnoreCase))
            {
                string recOut = parts.Length > 9 ? parts[9].Trim() : "";
                return RunBatchPoi(
                    parts[0].Trim(), parts[2].Trim(), parts[3].Trim(), parts[4].Trim(),
                    parts[6].Trim(), parts[7].Trim(), parts[8].Trim(), recOut);
            }

            string clusterPath = parts[0].Trim();
            int seed;
            if (!int.TryParse(parts[1].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out seed) || seed <= 0)
                return "ERR bad-seed";
            int worldIndex;
            if (!int.TryParse(parts[2].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out worldIndex) || worldIndex < 0)
                return "ERR bad-world-index";
            string activeDlcCsv = parts[3].Trim();
            string storyArg = parts[4].Trim();
            string outPath = parts[5].Trim();
            string mixingCode = parts.Length > 6 ? parts[6].Trim() : "";
            bool fastPoi = parts.Length > 7 && string.Equals(parts[7].Trim(), "FASTPOI", StringComparison.OrdinalIgnoreCase);
            if (string.IsNullOrEmpty(outPath)) return "ERR bad-outpath";

            lock (s_lock)
            {
                CultureInfo prevCulture = Thread.CurrentThread.CurrentCulture;
                object cgs = null;
                string prevStoryCode = null;
                string prevMixingCode = null;
                bool touchedStoryCode = false;
                bool touchedMixingCode = false;
                try
                {
                    Thread.CurrentThread.CurrentCulture = CultureInfo.InvariantCulture;
                    string initErr;
                    if (!InitReflection(out initErr)) return "ERR " + initErr;

                    bool inSave = (s_fWorldInst != null && s_fWorldInst.GetValue(null) != null);
                    // CRITICAL SAFETY GUARD (Step 0): Never mutate Grid / SettingsCache / WorldGen
                    // inside a live save's game process; in-save preview must run in an isolated worker.
                    if (!s_isHeadlessWorker && inSave)
                        return "ERR in-save-disabled";

                    Stopwatch sw = Stopwatch.StartNew();

                    if (!IsSettingsCachePopulated())
                        s_mWgLoadSettingsInternal.Invoke(null, new object[] { true, false });

                    bool tcInitted = false;
                    if (s_pTcInitted != null) tcInitted = (bool)s_pTcInitted.GetValue(null, null);
                    else if (s_fTcInitted != null) tcInitted = (bool)s_fTcInitted.GetValue(null);
                    if (!tcInitted)
                        s_mTcInit.Invoke(null, null);

                    if (s_fWgVoidElem.GetValue(null) == null)
                        s_mWgSetupDefaultElems.Invoke(null, null);

                    IList elementsList = s_fElements.GetValue(null) as IList;
                    if (elementsList == null || elementsList.Count == 0)
                        return "ERR no-elements";

                    object clusterLayoutsObj = s_fScClusters.GetValue(null);
                    if (clusterLayoutsObj == null)
                        return "ERR no-clusterlayouts";

                    object layoutObj = s_mScGetClusterData.Invoke(clusterLayoutsObj, new object[] { clusterPath });
                    if (layoutObj == null)
                        layoutObj = FindClusterFallback(clusterLayoutsObj, clusterPath);
                    if (layoutObj == null)
                        return "ERR unknown-cluster:" + clusterPath;

                    // Temporarily apply explicit Story / Mixing codes if passed, always restoring in finally.
                    cgs = GetCustomGameSettingsInstance();
                    if (cgs != null)
                    {
                        if (storyArg.StartsWith("CODE:", StringComparison.OrdinalIgnoreCase) &&
                            s_mCgsGetStoryCode != null && s_mCgsParseStoryCode != null)
                        {
                            prevStoryCode = s_mCgsGetStoryCode.Invoke(cgs, null) as string;
                            string targetStoryCode = storyArg.Substring(5).Trim();
                            if (!string.IsNullOrEmpty(targetStoryCode) && !string.Equals(targetStoryCode, prevStoryCode, StringComparison.Ordinal))
                            {
                                s_mCgsParseStoryCode.Invoke(cgs, new object[] { targetStoryCode });
                                touchedStoryCode = true;
                            }
                        }
                        if (!string.IsNullOrEmpty(mixingCode) &&
                            s_mCgsGetMixCode != null && s_mCgsParseMixCode != null)
                        {
                            prevMixingCode = s_mCgsGetMixCode.Invoke(cgs, null) as string;
                            if (!string.Equals(mixingCode, prevMixingCode, StringComparison.Ordinal))
                            {
                                s_mCgsParseMixCode.Invoke(cgs, new object[] { mixingCode });
                                touchedMixingCode = true;
                            }
                        }
                    }

                    Type tLayout = layoutObj.GetType();
                    IList placements = tLayout.GetProperty("worldPlacements", ALL).GetValue(layoutObj, null) as IList;
                    if (placements == null || worldIndex >= placements.Count)
                        return "ERR bad-world-idx:" + worldIndex;

                    int startWorldIndex = (int)tLayout.GetProperty("startWorldIndex", ALL).GetValue(layoutObj, null);
                    object worldsObj = s_fScWorlds.GetValue(null);

                    int savedGridW = (int)s_fGridW.GetValue(null);
                    int savedGridH = (int)s_fGridH.GetValue(null);
                    int savedGridC = (int)s_fGridC.GetValue(null);
                    float savedGridWm = s_fGridWm != null ? (float)s_fGridWm.GetValue(null) : 0f;
                    float savedGridHm = s_fGridHm != null ? (float)s_fGridHm.GetValue(null) : 0f;
                    float savedGridCellSize = s_fGridCellSize != null ? (float)s_fGridCellSize.GetValue(null) : 1f;
                    float savedGridHalfCellSize = s_fGridHalfCellSize != null ? (float)s_fGridHalfCellSize.GetValue(null) : 0.5f;

                    SavedPlacementState[] savedPlacements = new SavedPlacementState[placements.Count];
                    Type tWp = placements[0].GetType();
                    FieldInfo fWpX = tWp.GetField("<x>k__BackingField", ALL);
                    FieldInfo fWpY = tWp.GetField("<y>k__BackingField", ALL);
                    FieldInfo fWpW = tWp.GetField("<width>k__BackingField", ALL);
                    FieldInfo fWpH = tWp.GetField("<height>k__BackingField", ALL);
                    FieldInfo fWpStart = tWp.GetField("<startWorld>k__BackingField", ALL);
                    PropertyInfo pWpWorld = tWp.GetProperty("world", ALL);
                    PropertyInfo pWpWorldMixing = tWp.GetProperty("worldMixing", ALL);
                    MethodInfo mWpSetSize = tWp.GetMethod("SetSize", ALL);
                    MethodInfo mWpUndoMix = tWp.GetMethod("UndoWorldMixing", ALL);

                    for (int i = 0; i < placements.Count; i++)
                    {
                        object wp = placements[i];
                        savedPlacements[i] = new SavedPlacementState
                        {
                            WorldPath = pWpWorld.GetValue(wp, null) as string,
                            X = (int)fWpX.GetValue(wp),
                            Y = (int)fWpY.GetValue(wp),
                            W = (int)fWpW.GetValue(wp),
                            H = (int)fWpH.GetValue(wp),
                            StartWorld = (bool)fWpStart.GetValue(wp)
                        };
                    }

                    // Snapshots for world lists in case WorldMixing appends additional rules/subworlds to a shared ProcGen.World
                    object mixedSettingsWorld = null;
                    IList listRules = null, listSubworlds = null, listUnknown = null, listSeasons = null;
                    int origRulesCnt = -1, origSubCnt = -1, origUnkCnt = -1, origSeaCnt = -1;
                    bool prevKcrIgnoreAll = false;
                    bool hasKcrIgnoreAll = false;
                    bool prevDebugDisabled = false;
                    bool hasDebugDisabled = false;

                    try
                    {
                        if (s_fKcrIgnoreAll != null && s_fKcrIgnoreAll.IsStatic)
                        {
                            try
                            {
                                prevKcrIgnoreAll = (bool)s_fKcrIgnoreAll.GetValue(null);
                                hasKcrIgnoreAll = true;
                                s_fKcrIgnoreAll.SetValue(null, true);
                            }
                            catch { }
                        }
                        if (s_fDebugLoggingDisabled != null && s_fDebugLoggingDisabled.IsStatic)
                        {
                            try
                            {
                                prevDebugDisabled = (bool)s_fDebugLoggingDisabled.GetValue(null);
                                hasDebugDisabled = true;
                                s_fDebugLoggingDisabled.SetValue(null, true);
                            }
                            catch { }
                        }
                        // Apply WorldgenMixing if active in CustomGameSettings
                        if (s_mDoWorldMixing != null && cgs != null && s_mCgsGetActiveWorldMix != null)
                        {
                            try
                            {
                                IList activeMix = s_mCgsGetActiveWorldMix.Invoke(cgs, null) as IList;
                                if (activeMix != null && activeMix.Count > 0)
                                {
                                    ParameterInfo[] pms = s_mDoWorldMixing.GetParameters();
                                    object arg0 = layoutObj;
                                    if (pms.Length > 0 && s_tMutatedLayout != null && pms[0].ParameterType == s_tMutatedLayout)
                                        arg0 = Activator.CreateInstance(s_tMutatedLayout, new object[] { layoutObj });
                                    s_mDoWorldMixing.Invoke(null, new object[] { arg0, seed, false, true });
                                }
                            }
                            catch { }
                        }

                        for (int i = 0; i < placements.Count; i++)
                        {
                            object wp = placements[i];
                            string wid = pWpWorld.GetValue(wp, null) as string;
                            object wData = s_mScGetWorldData.Invoke(worldsObj, new object[] { wid });
                            object wSize = wData.GetType().GetProperty("worldsize", ALL).GetValue(wData, null);
                            mWpSetSize.Invoke(wp, new object[] { wSize });
                            fWpStart.SetValue(wp, i == startWorldIndex);
                        }

                        s_mBestFitWorlds.Invoke(null, new object[] { placements, false });

                        object targetWp = placements[worldIndex];
                        int wpX = (int)fWpX.GetValue(targetWp);
                        int wpY = (int)fWpY.GetValue(targetWp);
                        string targetWorldId = pWpWorld.GetValue(targetWp, null) as string;
                        object targetWorld = s_mScGetWorldData.Invoke(worldsObj, new object[] { targetWorldId });
                        Type tWorldDef = targetWorld.GetType();
                        object targetSize = tWorldDef.GetProperty("worldsize", ALL).GetValue(targetWorld, null);
                        int sizeX = (int)s_fV2ix.GetValue(targetSize);
                        int sizeY = (int)s_fV2iy.GetValue(targetSize);
                        int hiddenY = (int)tWorldDef.GetProperty("hiddenY", ALL).GetValue(targetWorld, null);
                        string worldDisplayName = ResolveWorldDisplayName(targetWorld, targetWorldId);

                        int geyserGlobalSeed = (seed > 0) ? unchecked(seed + Math.Max(0, placements.Count - 1)) : seed;
                        int wSeed = (seed > 0) ? unchecked(seed + worldIndex) : seed;
                        List<string> chosenTraits = s_mScGetRandomTraits.Invoke(null, new object[] { wSeed, targetWorld }) as List<string>;
                        if (chosenTraits == null) chosenTraits = new List<string>();
                        List<string> storyTraits = BuildStoryTraitList(storyArg);

                        object wg = s_cWg4.Invoke(new object[] { targetWorldId, chosenTraits, storyTraits, false });
                        s_mWgSetSize.Invoke(wg, new object[] { sizeX, sizeY });
                        object posObj = s_cVector2I.Invoke(new object[] { wpX, wpY });
                        s_mWgSetPos.Invoke(wg, new object[] { posObj });
                        s_mWgSetHiddenY.Invoke(wg, new object[] { hiddenY });
                        bool isStart = (worldIndex == startWorldIndex);
                        if (s_fWgIsStarting != null) s_fWgIsStarting.SetValue(wg, isStart);

                        // Apply placement.worldMixing overrides onto wg.Settings.world (mirroring Cluster.InitializeWorlds)
                        if (pWpWorldMixing != null && s_pWgSettings != null)
                        {
                            try
                            {
                                object wm = pWpWorldMixing.GetValue(targetWp, null);
                                if (wm != null)
                                {
                                    FieldInfo fApplied = wm.GetType().GetField("mixingWasApplied", ALL);
                                    bool applied = fApplied != null && (bool)fApplied.GetValue(wm);
                                    if (applied)
                                    {
                                        object wgs = s_pWgSettings.GetValue(wg, null);
                                        mixedSettingsWorld = wgs != null ? wgs.GetType().GetProperty("world", ALL).GetValue(wgs, null) : null;
                                        if (mixedSettingsWorld != null)
                                        {
                                            Type tw = mixedSettingsWorld.GetType();
                                            listRules = tw.GetProperty("worldTemplateRules", ALL).GetValue(mixedSettingsWorld, null) as IList;
                                            listSubworlds = tw.GetProperty("subworldFiles", ALL).GetValue(mixedSettingsWorld, null) as IList;
                                            PropertyInfo pUnk = tw.GetProperty("unknownCellsAllowedSubworlds", ALL);
                                            PropertyInfo pSea = tw.GetProperty("seasons", ALL);
                                            listUnknown = pUnk != null ? (pUnk.GetValue(mixedSettingsWorld, null) as IList) : null;
                                            listSeasons = pSea != null ? (pSea.GetValue(mixedSettingsWorld, null) as IList) : null;
                                            if (listRules != null) origRulesCnt = listRules.Count;
                                            if (listSubworlds != null) origSubCnt = listSubworlds.Count;
                                            if (listUnknown != null) origUnkCnt = listUnknown.Count;
                                            if (listSeasons != null) origSeaCnt = listSeasons.Count;

                                            PropertyInfo pAddRules = wm.GetType().GetProperty("additionalWorldTemplateRules", ALL);
                                            PropertyInfo pAddSubs = wm.GetType().GetProperty("additionalSubworldFiles", ALL);
                                            PropertyInfo pAddUnk = wm.GetType().GetProperty("additionalUnknownCellFilters", ALL);
                                            PropertyInfo pAddSea = wm.GetType().GetProperty("additionalSeasons", ALL);
                                            AddRangeSafe(listRules, pAddRules != null ? pAddRules.GetValue(wm, null) as IEnumerable : null);
                                            AddRangeSafe(listSubworlds, pAddSubs != null ? pAddSubs.GetValue(wm, null) as IEnumerable : null);
                                            MethodInfo mAddUnk = tw.GetMethod("AddUnknownCellsAllowedSubworlds", ALL);
                                            MethodInfo mAddSea = tw.GetMethod("AddSeasons", ALL);
                                            if (mAddUnk != null && pAddUnk != null) mAddUnk.Invoke(mixedSettingsWorld, new object[] { pAddUnk.GetValue(wm, null) });
                                            if (mAddSea != null && pAddSea != null) mAddSea.Invoke(mixedSettingsWorld, new object[] { pAddSea.GetValue(wm, null) });
                                        }
                                    }
                                }
                            }
                            catch { }
                        }

                        s_lastGenError = null;
                        s_mWgInitialise.Invoke(wg, new object[] { s_progressCb, s_errorCb, wSeed, wSeed, wSeed, wSeed, false, false });

                        bool useFastPoi = fastPoi && CanRunFastPoi(wg);
                        if (!inSave && !useFastPoi)
                        {
                            s_mGridReset.Invoke(null, new object[] { sizeX, sizeY });
                        }
                        else
                        {
                            s_fGridW.SetValue(null, sizeX);
                            s_fGridH.SetValue(null, sizeY);
                            s_fGridC.SetValue(null, sizeX * sizeY);
                            if (s_fGridWm != null) s_fGridWm.SetValue(null, (float)sizeX);
                            if (s_fGridHm != null) s_fGridHm.SetValue(null, (float)sizeY);
                            if (s_fGridCellSize != null) s_fGridCellSize.SetValue(null, 1f);
                            if (s_fGridHalfCellSize != null) s_fGridHalfCellSize.SetValue(null, 0.5f);
                        }

                        if (useFastPoi)
                        {
                            string fastErr;
                            int fastBaseX, fastBaseY;
                            List<PoiOut> fastPois = TryRunFastPoi(wg, sizeX, sizeY, wpX, wpY, geyserGlobalSeed, wSeed, activeDlcCsv, out fastBaseX, out fastBaseY, out fastErr);
                            if (fastErr != null)
                                return fastErr;
                            if (fastPois != null)
                            {
                                sw.Stop();
                                string fastTraits = FormatTraitsSummary(chosenTraits);
                                WritePoiOnlyPreview(
                                    outPath, clusterPath, seed, worldIndex, worldDisplayName,
                                    sizeX, sizeY, wpX, wpY, fastBaseX, fastBaseY, (int)sw.ElapsedMilliseconds,
                                    fastTraits, fastPois);
                                return string.Format(CultureInfo.InvariantCulture,
                                    "OK fp w:{0} h:{1} pois:{2} ms:{3}", sizeX, sizeY, fastPois.Count, sw.ElapsedMilliseconds);
                            }
                            if (!inSave) s_mGridReset.Invoke(null, new object[] { sizeX, sizeY });
                        }

                        bool okGen = (bool)s_mWgGenOffline.Invoke(wg, null);
                        if (!okGen)
                            return "ERR gen-offline:" + SanitizeSingleLine(s_lastGenError ?? "unknown");

                        s_mWgFinalizeStart.Invoke(wg, null);

                        object simData = Activator.CreateInstance(s_tSimData);
                        Type tWorldTrait = s_asmFp.GetType("ProcGen.WorldTrait", true);
                        object placedStories = Activator.CreateInstance(typeof(List<>).MakeGenericType(tWorldTrait));
                        MemoryStream dummyStream = new MemoryStream();
                        BinaryWriter dummyWriter = new BinaryWriter(dummyStream);
                        object[] renderArgs = new object[] { false, (uint)seed, dummyWriter, simData, worldIndex, placedStories, isStart };
                        bool okRender = (bool)s_mWgRenderOffline.Invoke(wg, renderArgs);
                        simData = renderArgs[3];
                        if (!okRender || simData == null)
                            return "ERR render-offline:" + SanitizeSingleLine(s_lastGenError ?? "unknown");

                        Array simCells = s_tSimData.GetField("cells", ALL).GetValue(simData) as Array;
                        if (simCells == null || simCells.Length < sizeX * sizeY)
                            return "ERR bad-simcells";

                        int totalCells = sizeX * sizeY;
                        ushort[] outElem = new ushort[totalCells];
                        short[] outTemp = new short[totalCells];
                        s_extractCells(simCells, outElem, outTemp);

                        object wgData = s_pWgData.GetValue(wg, null);
                        byte[] zoneGrid = RasterizeBiomes(wg, wgData, sizeX, sizeY, wpX, wpY);

                        int baseStartX, baseStartY;
                        List<PoiOut> pois = ExtractPois(wgData, geyserGlobalSeed, wpX, wpY, sizeX, sizeY, activeDlcCsv, out baseStartX, out baseStartY);

                        sw.Stop();
                        string traitsSummary = FormatTraitsSummary(chosenTraits);

                        WriteBinaryPreview(
                            outPath, clusterPath, seed, worldIndex, worldDisplayName,
                            sizeX, sizeY, wpX, wpY, baseStartX, baseStartY, (int)sw.ElapsedMilliseconds,
                            traitsSummary, elementsList, outElem, outTemp, zoneGrid, pois);

                        return string.Format(CultureInfo.InvariantCulture,
                            "OK w:{0} h:{1} pois:{2} ms:{3}", sizeX, sizeY, pois.Count, sw.ElapsedMilliseconds);
                    }
                    finally
                    {
                        if (hasDebugDisabled && s_fDebugLoggingDisabled != null)
                        {
                            try { s_fDebugLoggingDisabled.SetValue(null, prevDebugDisabled); } catch { }
                        }
                        if (hasKcrIgnoreAll && s_fKcrIgnoreAll != null)
                        {
                            try { s_fKcrIgnoreAll.SetValue(null, prevKcrIgnoreAll); } catch { }
                        }

                        TruncateList(listRules, origRulesCnt);
                        TruncateList(listSubworlds, origSubCnt);
                        TruncateList(listUnknown, origUnkCnt);
                        TruncateList(listSeasons, origSeaCnt);

                        for (int i = 0; i < placements.Count; i++)
                        {
                            object wp = placements[i];
                            if (mWpUndoMix != null) { try { mWpUndoMix.Invoke(wp, null); } catch { } }
                            if (!string.IsNullOrEmpty(savedPlacements[i].WorldPath))
                                pWpWorld.SetValue(wp, savedPlacements[i].WorldPath, null);
                            fWpX.SetValue(wp, savedPlacements[i].X);
                            fWpY.SetValue(wp, savedPlacements[i].Y);
                            fWpW.SetValue(wp, savedPlacements[i].W);
                            fWpH.SetValue(wp, savedPlacements[i].H);
                            fWpStart.SetValue(wp, savedPlacements[i].StartWorld);
                        }
                        s_fGridW.SetValue(null, savedGridW);
                        s_fGridH.SetValue(null, savedGridH);
                        s_fGridC.SetValue(null, savedGridC);
                        if (s_fGridWm != null) s_fGridWm.SetValue(null, savedGridWm);
                        if (s_fGridHm != null) s_fGridHm.SetValue(null, savedGridHm);
                        if (s_fGridCellSize != null) s_fGridCellSize.SetValue(null, savedGridCellSize);
                        if (s_fGridHalfCellSize != null) s_fGridHalfCellSize.SetValue(null, savedGridHalfCellSize);
                    }
                }
                catch (Exception e)
                {
                    Exception inner = e;
                    while (inner.InnerException != null) inner = inner.InnerException;
                    string st = inner.StackTrace ?? e.StackTrace ?? "";
                    if (st.Length > 700) st = st.Substring(0, 700);
                    return "ERR exc:" + inner.GetType().Name + ":" + inner.Message + " | " + st.Replace('\r', ' ').Replace('\n', ' ');
                }
                finally
                {
                    if (cgs != null)
                    {
                        if (touchedStoryCode && s_mCgsParseStoryCode != null)
                        {
                            try { s_mCgsParseStoryCode.Invoke(cgs, new object[] { prevStoryCode ?? "" }); } catch { }
                        }
                        if (touchedMixingCode && s_mCgsParseMixCode != null)
                        {
                            try { s_mCgsParseMixCode.Invoke(cgs, new object[] { prevMixingCode ?? "" }); } catch { }
                        }
                    }
                    Thread.CurrentThread.CurrentCulture = prevCulture;
                }
            }
        }

        static bool CanApplyModifyLayoutTags()
        {
            return s_mTsDoesCellMatchFilters != null && s_pTcNode != null && s_fNodeTags != null &&
                   s_mTagSetAdd != null && s_mTagSetRemove != null && s_cTagStr != null &&
                   s_pModRuleFilter != null && s_pModRuleAddTags != null && s_pModRuleRemoveTags != null;
        }

        static object GetOrCreateTagObj(string tagName)
        {
            if (string.IsNullOrEmpty(tagName) || s_cTagStr == null) return null;
            object cached;
            if (s_tagObjCache.TryGetValue(tagName, out cached)) return cached;
            object created = s_cTagStr.Invoke(new object[] { tagName });
            s_tagObjCache[tagName] = created;
            return created;
        }

        static void ApplyModifyLayoutTags(object worldObj, IList terrainCells)
        {
            if (worldObj == null || terrainCells == null || terrainCells.Count == 0 || !CanApplyModifyLayoutTags())
                return;
            PropertyInfo pMod = worldObj.GetType().GetProperty("modifyLayoutTags", ALL);
            if (pMod == null) return;
            IList rules = pMod.GetValue(worldObj, null) as IList;
            if (rules == null || rules.Count == 0) return;

            object[] matchArgs = new object[2];
            object[] tagArgs = new object[1];
            for (int ri = 0; ri < rules.Count; ri++)
            {
                object rule = rules[ri];
                if (rule == null) continue;
                object filters = s_pModRuleFilter.GetValue(rule, null);
                if (filters == null) continue;
                IEnumerable addTags = s_pModRuleAddTags.GetValue(rule, null) as IEnumerable;
                IEnumerable remTags = s_pModRuleRemoveTags.GetValue(rule, null) as IEnumerable;

                for (int ti = 0; ti < terrainCells.Count; ti++)
                {
                    object tc = terrainCells[ti];
                    if (tc == null) continue;
                    matchArgs[0] = tc;
                    matchArgs[1] = filters;
                    if (!(bool)s_mTsDoesCellMatchFilters.Invoke(null, matchArgs))
                        continue;

                    object node = s_pTcNode.GetValue(tc, null);
                    if (node == null) continue;
                    object tagSet = s_fNodeTags.GetValue(node);
                    if (tagSet == null) continue;

                    if (addTags != null)
                    {
                        foreach (object t in addTags)
                        {
                            object tagObj = (t is string) ? GetOrCreateTagObj((string)t) : t;
                            if (tagObj != null)
                            {
                                tagArgs[0] = tagObj;
                                s_mTagSetAdd.Invoke(tagSet, tagArgs);
                            }
                        }
                    }
                    if (remTags != null)
                    {
                        foreach (object t in remTags)
                        {
                            object tagObj = (t is string) ? GetOrCreateTagObj((string)t) : t;
                            if (tagObj != null)
                            {
                                tagArgs[0] = tagObj;
                                s_mTagSetRemove.Invoke(tagSet, tagArgs);
                            }
                        }
                    }
                }
            }
        }

        static bool CanRunFastPoi(object wg)
        {
            if (wg == null ||
                s_mWgGenLayout == null || s_mWgPlaceTemplateSpawners == null ||
                s_fWgMyRandom == null || s_fWgPoiBounds == null || s_fWgClaimedPoiCells == null ||
                s_mTsDetermineTemplates == null || s_fTspPos == null || s_fTspContainer == null)
                return false;
            try
            {
                object wgs = s_pWgSettings != null ? s_pWgSettings.GetValue(wg, null) : null;
                object worldObj = wgs != null ? wgs.GetType().GetProperty("world", ALL).GetValue(wgs, null) : null;
                if (worldObj != null)
                {
                    PropertyInfo pMod = worldObj.GetType().GetProperty("modifyLayoutTags", ALL);
                    if (pMod != null)
                    {
                        IList rules = pMod.GetValue(worldObj, null) as IList;
                        if (rules != null && rules.Count > 0 && !CanApplyModifyLayoutTags()) return false;
                    }
                }
            }
            catch { return false; }
            return true;
        }

        static void PrepareFastSimDataForBorder(int total)
        {
            if (s_cachedSimData == null || s_cachedSimDataCells != total)
            {
                object sd = Activator.CreateInstance(s_tSimData);
                s_mSimDataInit.Invoke(sd, new object[] { total });
                s_cachedSimData = sd;
                s_cachedSimDataCells = total;
            }
            ushort vacIdx = 0;
            if (s_fWgVacuumElem != null && s_fElemIdx != null)
            {
                object vacObj = s_fWgVacuumElem.GetValue(null);
                if (vacObj != null)
                    vacIdx = Convert.ToUInt16(s_fElemIdx.GetValue(vacObj), CultureInfo.InvariantCulture);
            }
            Array simCells = s_fSimDataCells != null ? (s_fSimDataCells.GetValue(s_cachedSimData) as Array) : null;
            if (simCells != null && s_fillCellElemIdx != null)
                s_fillCellElemIdx(simCells, vacIdx);
        }

        static List<PoiOut> TryRunFastPoi(
            object wg, int sizeX, int sizeY, int wpX, int wpY, int clusterSeed, int wSeed, string activeDlcCsv,
            out int baseStartX, out int baseStartY, out string err)
        {
            baseStartX = sizeX / 2;
            baseStartY = sizeY / 2;
            err = null;

            bool okLayout = (bool)s_mWgGenLayout.Invoke(wg, new object[] { s_progressCb });
            if (!okLayout)
            {
                err = "ERR gen-offline:" + SanitizeSingleLine(s_lastGenError ?? "layout-failed");
                return null;
            }

            s_mWgFinalizeStart.Invoke(wg, null);

            object wgData = s_pWgData.GetValue(wg, null);
            object wgSettings = s_pWgSettings.GetValue(wg, null);
            object poiBounds = Activator.CreateInstance(s_fWgPoiBounds.FieldType);
            s_fWgPoiBounds.SetValue(wg, poiBounds);

            bool drawBorder = false;
            try
            {
                MethodInfo mGetBool = wgSettings != null ? wgSettings.GetType().GetMethod("GetBoolSetting", ALL, null, new Type[] { typeof(string) }, null) : null;
                if (mGetBool != null)
                    drawBorder = (bool)mGetBool.Invoke(wgSettings, new object[] { "DrawWorldBorder" });
            }
            catch { }

            if (drawBorder && s_mWgDrawWorldBorder != null && s_cSeededRandomInt != null && s_mSimDataInit != null)
            {
                PrepareFastSimDataForBorder(sizeX * sizeY);
                object borderRng = s_cSeededRandomInt.Invoke(new object[] { 0 });
                HashSet<int> borderCells = new HashSet<int>();
                object chunkWorld = wgData.GetType().GetField("world", ALL).GetValue(wgData);
                object[] bArgs = new object[] { s_cachedSimData, chunkWorld, borderRng, borderCells, poiBounds, s_progressCb };
                s_mWgDrawWorldBorder.Invoke(wg, bArgs);
                poiBounds = bArgs[4];
                s_fWgPoiBounds.SetValue(wg, poiBounds);
            }

            object spawnData = wgData.GetType().GetField("gameSpawnData", ALL).GetValue(wgData);
            object worldLayout = wgData.GetType().GetField("worldLayout", ALL).GetValue(wgData);
            if (spawnData != null && worldLayout != null)
            {
                MethodInfo mGetStart = worldLayout.GetType().GetMethod("GetStartLocation", ALL);
                if (mGetStart != null)
                {
                    object startPos = mGetStart.Invoke(worldLayout, null);
                    FieldInfo fBsp = spawnData.GetType().GetField("baseStartPos", ALL);
                    if (fBsp != null && startPos != null) fBsp.SetValue(spawnData, startPos);
                }
            }

            IList terrainCells = wgData.GetType().GetField("terrainCells", ALL).GetValue(wgData) as IList;
            object worldObj = wgSettings != null ? wgSettings.GetType().GetProperty("world", ALL).GetValue(wgSettings, null) : null;
            ApplyModifyLayoutTags(worldObj, terrainCells);
            object myRandom = s_fWgMyRandom.GetValue(wg);
            Type tWorldTrait = s_asmFp.GetType("ProcGen.WorldTrait", true);
            object placedStories = Activator.CreateInstance(typeof(List<>).MakeGenericType(tWorldTrait));
            object[] tsArgs = new object[] { wgSettings, terrainCells, myRandom, poiBounds, false, placedStories, s_progressCb };

            IList spawners = null;
            try
            {
                spawners = s_mTsDetermineTemplates.Invoke(null, tsArgs) as IList;
            }
            catch (Exception ex)
            {
                Exception inner = ex;
                while (inner.InnerException != null) inner = inner.InnerException;
                string msg = null;
                try
                {
                    FieldInfo fUm = inner.GetType().GetField("userMessage", ALL);
                    if (fUm != null) msg = fUm.GetValue(inner) as string;
                }
                catch { }
                if (string.IsNullOrEmpty(msg)) msg = inner.Message;
                err = "ERR render-offline:" + SanitizeSingleLine(msg ?? "template-spawning-failed");
                return null;
            }

            poiBounds = tsArgs[3];
            s_fWgPoiBounds.SetValue(wg, poiBounds);

            if (spawners == null)
            {
                err = "ERR render-offline:" + SanitizeSingleLine(s_lastGenError ?? "template-spawning-null");
                return null;
            }

            object claimedPoi = s_fWgClaimedPoiCells.GetValue(wg);
            for (int i = 0; i < spawners.Count; i++)
            {
                object sp = spawners[i];
                object spPos = s_fTspPos.GetValue(sp);
                object spCont = s_fTspContainer.GetValue(sp);
                object[] pArgs = new object[] { spPos, spCont, claimedPoi };
                s_mWgPlaceTemplateSpawners.Invoke(wg, pArgs);
                claimedPoi = pArgs[2];
            }
            s_fWgClaimedPoiCells.SetValue(wg, claimedPoi);

            return ExtractPois(wgData, clusterSeed, wpX, wpY, sizeX, sizeY, activeDlcCsv, out baseStartX, out baseStartY);
        }

        public static string GenerateStarmap(string args)
        {
            if (string.IsNullOrEmpty(args)) return "ERR bad-args";
            string[] parts = args.Split('|');
            if (parts.Length < 6) return "ERR bad-args-count";
            string clusterPath = parts[0].Trim();
            int seed;
            if (!int.TryParse(parts[1].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out seed) || seed <= 0)
                return "ERR bad-seed";
            string activeDlcCsv = parts[2].Trim();
            string storyArg = parts[3].Trim();
            string mixingCode = parts[4].Trim();
            string outPath = parts[5].Trim();
            if (string.IsNullOrEmpty(outPath)) return "ERR bad-outpath";
            if (!string.IsNullOrEmpty(mixingCode) && !string.Equals(mixingCode, "0", StringComparison.OrdinalIgnoreCase))
                return "ERR custom-mixing-unsupported";

            lock (s_lock)
            {
                CultureInfo prevCulture = Thread.CurrentThread.CurrentCulture;
                object cgs = null;
                object prevCgs = null;
                bool createdCgs = false;
                string prevStoryCode = null;
                string prevMixingCode = null;
                bool touchedStoryCode = false;
                bool touchedMixingCode = false;
                IList placements = null;
                SavedPlacementState[] savedPlacements = null;
                FieldInfo fWpWidth = null, fWpHeight = null;
                MethodInfo mWpUndoMix = null;
                string tmpPath = null;
                SavedDlcMemState savedDlcSettings = null;
                bool touchedDlcSettings = false;
                try
                {
                    Thread.CurrentThread.CurrentCulture = CultureInfo.InvariantCulture;
                    string initErr;
                    if (!InitReflection(out initErr)) return "ERR " + initErr;
                    if (s_tClusterGen == null || s_cClusterGen == null ||
                        s_mClusterAssignLocations == null || s_mClusterGetLayout == null ||
                        s_fClusterWorlds == null || s_fClusterPoiPlacements == null || s_fClusterNumRings == null ||
                        s_mWgGetClusterLocation == null ||
                        s_tAxialI == null || s_fAxialQ == null || s_fAxialR == null || s_tWorldPlacement == null ||
                        s_fWpWorld == null || s_fWpX == null || s_fWpY == null || s_fWpStart == null ||
                        s_tDlcManager == null || s_mDlcIsContentSettingEnabled == null || s_fDlcSubscribedCache == null)
                        return "ERR no-starmap-api:" + DescribeMissingStarmapApi();
                    if (!s_isHeadlessWorker && s_fWorldInst != null && s_fWorldInst.GetValue(null) != null)
                        return "ERR in-save-disabled";
                    if (!IsSettingsCachePopulated())
                        s_mWgLoadSettingsInternal.Invoke(null, new object[] { true, false });

                    object clusterLayouts = s_fScClusters.GetValue(null);
                    if (clusterLayouts == null) return "ERR no-clusterlayouts";
                    object layout = s_mScGetClusterData.Invoke(clusterLayouts, new object[] { clusterPath });
                    if (layout == null) layout = FindClusterFallback(clusterLayouts, clusterPath);
                    if (layout == null) return "ERR unknown-cluster:" + clusterPath;

                    cgs = GetCustomGameSettingsInstance();
                    if (cgs == null && s_tCgs != null && s_fCgsInstance != null)
                    {
                        prevCgs = s_fCgsInstance.GetValue(null);
                        cgs = Activator.CreateInstance(s_tCgs);
                        s_fCgsInstance.SetValue(null, cgs);
                        createdCgs = true;
                        try
                        {
                            MethodInfo onPrefabInit = s_tCgs.GetMethod("OnPrefabInit", ALL, null, Type.EmptyTypes, null);
                            if (onPrefabInit != null) onPrefabInit.Invoke(cgs, null);
                            MethodInfo disableMixing = s_tCgs.GetMethod("DisableAllMixing", ALL, null, Type.EmptyTypes, null);
                            if (disableMixing != null) disableMixing.Invoke(cgs, null);
                            MethodInfo survivalDefaults = s_tCgs.GetMethod("SetSurvivalDefaults", ALL, null, Type.EmptyTypes, null);
                            if (survivalDefaults != null) survivalDefaults.Invoke(cgs, null);
                        }
                        catch { }
                    }
                    if (cgs != null && storyArg.StartsWith("CODE:", StringComparison.OrdinalIgnoreCase) &&
                        s_mCgsGetStoryCode != null && s_mCgsParseStoryCode != null)
                    {
                        prevStoryCode = s_mCgsGetStoryCode.Invoke(cgs, null) as string;
                        string targetStoryCode = storyArg.Substring(5).Trim();
                        if (!string.IsNullOrEmpty(targetStoryCode) && !string.Equals(targetStoryCode, prevStoryCode, StringComparison.OrdinalIgnoreCase))
                        {
                            s_mCgsParseStoryCode.Invoke(cgs, new object[] { targetStoryCode });
                            touchedStoryCode = true;
                        }
                    }

                    if (cgs != null && s_mCgsGetMixCode != null && s_mCgsParseMixCode != null)
                    {
                        prevMixingCode = s_mCgsGetMixCode.Invoke(cgs, null) as string;
                        if (!string.Equals(prevMixingCode, "0", StringComparison.OrdinalIgnoreCase))
                        {
                            s_mCgsParseMixCode.Invoke(cgs, new object[] { "0" });
                            touchedMixingCode = true;
                        }
                    }

                    Type tLayout = layout.GetType();
                    placements = tLayout.GetProperty("worldPlacements", ALL).GetValue(layout, null) as IList;
                    if (placements == null || placements.Count == 0) return "ERR empty-layout";
                    Type placementType = placements[0].GetType();
                    fWpWidth = placementType.GetField("<width>k__BackingField", ALL);
                    fWpHeight = placementType.GetField("<height>k__BackingField", ALL);
                    mWpUndoMix = placementType.GetMethod("UndoWorldMixing", ALL);
                    savedPlacements = new SavedPlacementState[placements.Count];
                    for (int i = 0; i < placements.Count; i++)
                    {
                        object wp = placements[i];
                        savedPlacements[i] = new SavedPlacementState
                        {
                            WorldPath = s_fWpWorld.GetValue(wp) as string,
                            X = Convert.ToInt32(s_fWpX.GetValue(wp)),
                            Y = Convert.ToInt32(s_fWpY.GetValue(wp)),
                            W = fWpWidth != null ? Convert.ToInt32(fWpWidth.GetValue(wp)) : 0,
                            H = fWpHeight != null ? Convert.ToInt32(fWpHeight.GetValue(wp)) : 0,
                            StartWorld = Convert.ToBoolean(s_fWpStart.GetValue(wp))
                        };
                    }

                    object cluster = Activator.CreateInstance(s_tClusterGen, new object[]
                    {
                        clusterPath, seed, BuildStoryTraitList(storyArg), false, true, false
                    });
                    object activeLayout = s_mClusterGetLayout.Invoke(cluster, null) ?? layout;
                    IList worlds = activeLayout.GetType().GetProperty("worldPlacements", ALL).GetValue(activeLayout, null) as IList;
                    IDictionary layoutPois = activeLayout.GetType().GetProperty("poiPlacements", ALL).GetValue(activeLayout, null) as IDictionary;
                    IDictionary clusterPois = s_fClusterPoiPlacements.GetValue(cluster) as IDictionary;
                    if (clusterPois == null)
                        return "ERR poi-dict-create:" + (s_fClusterPoiPlacements != null ? s_fClusterPoiPlacements.FieldType.FullName : "null");
                    clusterPois.Clear();
                    if (layoutPois != null)
                        foreach (DictionaryEntry de in layoutPois) clusterPois[de.Key] = de.Value;
                    s_fClusterPoiPlacements.SetValue(cluster, clusterPois);

                    savedDlcSettings = ApplyTemporaryDlcSettings(activeDlcCsv);
                    touchedDlcSettings = savedDlcSettings != null && savedDlcSettings.HasChanges;
                    bool assigned = Convert.ToBoolean(s_mClusterAssignLocations.Invoke(cluster, null));
                    if (!assigned) return "ERR assign-starmap";

                    int rings = s_fClusterNumRings != null ? Convert.ToInt32(s_fClusterNumRings.GetValue(cluster)) : 0;
                    IList generatedWorlds = s_fClusterWorlds.GetValue(cluster) as IList;
                    IDictionary poiPlacements = s_fClusterPoiPlacements.GetValue(cluster) as IDictionary;
                    if (worlds == null || generatedWorlds == null || generatedWorlds.Count == 0 ||
                        generatedWorlds.Count != worlds.Count || poiPlacements == null)
                        return "ERR empty-starmap";

                    HashSet<string> poiCells = new HashSet<string>(StringComparer.Ordinal);
                    foreach (DictionaryEntry de in poiPlacements)
                    {
                        object axial = de.Key;
                        string prefab = de.Value as string;
                        if (axial == null || string.IsNullOrEmpty(prefab)) continue;
                        int q = Convert.ToInt32(s_fAxialQ.GetValue(axial));
                        int r = Convert.ToInt32(s_fAxialR.GetValue(axial));
                        poiCells.Add(q + "," + r);
                    }

                    string dir = Path.GetDirectoryName(outPath);
                    if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir)) Directory.CreateDirectory(dir);
                    string tmp = outPath + ".tmp";
                    tmpPath = tmp;
                    using (StreamWriter sw = new StreamWriter(tmp, false, new UTF8Encoding(false)))
                    {
                        sw.WriteLine("ONIS1");
                        sw.WriteLine("CLUSTER\t" + CleanCell(clusterPath));
                        sw.WriteLine("SEED\t" + seed.ToString(CultureInfo.InvariantCulture));
                        sw.WriteLine("DLC\t" + CleanCell(activeDlcCsv));
                        sw.WriteLine("RINGS\t" + rings.ToString(CultureInfo.InvariantCulture));
                        sw.WriteLine("WORLDS\t" + generatedWorlds.Count.ToString(CultureInfo.InvariantCulture));
                        object worldsObj = s_fScWorlds.GetValue(null);
                        for (int i = 0; i < generatedWorlds.Count; i++)
                        {
                            object wp = worlds[i];
                            object wg = generatedWorlds[i];
                            object axial = s_mWgGetClusterLocation.Invoke(wg, null);
                            if (axial == null) return "ERR missing-cluster-location";
                            string worldId = s_fWpWorld.GetValue(wp) as string ?? "";
                            string worldName = ResolveWorldName(worldsObj, worldId);
                            int q = Convert.ToInt32(s_fAxialQ.GetValue(axial));
                            int r = Convert.ToInt32(s_fAxialR.GetValue(axial));
                            bool start = Convert.ToBoolean(s_fWpStart.GetValue(wp));
                            sw.WriteLine(string.Format(CultureInfo.InvariantCulture,
                                "WORLD\t{0}\t{1}\t{2}\t{3}\t{4}\t{5}",
                                i, q, r, start ? 1 : 0, CleanCell(worldId), CleanCell(worldName)));
                        }
                        sw.WriteLine("POICELLS\t" + poiCells.Count.ToString(CultureInfo.InvariantCulture));
                        foreach (DictionaryEntry de in poiPlacements)
                        {
                            object axial = de.Key;
                            string prefab = de.Value as string;
                            if (axial == null || string.IsNullOrEmpty(prefab)) continue;
                            int q = Convert.ToInt32(s_fAxialQ.GetValue(axial));
                            int r = Convert.ToInt32(s_fAxialR.GetValue(axial));
                            sw.WriteLine(string.Format(CultureInfo.InvariantCulture,
                                "POI\t{0}\t{1}\t{2}\t{3}",
                                q, r, CleanCell(prefab), CleanCell(ResolvePoiName(prefab))));
                        }
                    }
                    if (File.Exists(outPath)) File.Delete(outPath);
                    File.Move(tmp, outPath);
                    return "OK starmap:" + generatedWorlds.Count + ":" + poiPlacements.Count;
                }
                catch (Exception e)
                {
                    Exception inner = e;
                    while (inner.InnerException != null) inner = inner.InnerException;
                    return "ERR starmap:" + inner.GetType().Name + ":" + SanitizeSingleLine(inner.Message);
                }
                finally
                {
                    if (savedPlacements != null && placements != null)
                    {
                        for (int i = 0; i < savedPlacements.Length && i < placements.Count; i++)
                        {
                            object wp = placements[i];
                            try
                            {
                                if (mWpUndoMix != null) mWpUndoMix.Invoke(wp, null);
                                s_fWpWorld.SetValue(wp, savedPlacements[i].WorldPath);
                                s_fWpX.SetValue(wp, savedPlacements[i].X);
                                s_fWpY.SetValue(wp, savedPlacements[i].Y);
                                if (fWpWidth != null) fWpWidth.SetValue(wp, savedPlacements[i].W);
                                if (fWpHeight != null) fWpHeight.SetValue(wp, savedPlacements[i].H);
                                s_fWpStart.SetValue(wp, savedPlacements[i].StartWorld);
                            }
                            catch { }
                        }
                    }
                    if (touchedStoryCode && cgs != null && prevStoryCode != null && s_mCgsParseStoryCode != null)
                    {
                        try { s_mCgsParseStoryCode.Invoke(cgs, new object[] { prevStoryCode }); } catch { }
                    }
                    if (touchedMixingCode && cgs != null && prevMixingCode != null && s_mCgsParseMixCode != null)
                    {
                        try { s_mCgsParseMixCode.Invoke(cgs, new object[] { prevMixingCode }); } catch { }
                    }
                    if (createdCgs && s_fCgsInstance != null)
                    {
                        try { s_fCgsInstance.SetValue(null, prevCgs); } catch { }
                    }
                    if (touchedDlcSettings)
                    {
                        try { RestoreTemporaryDlcSettings(savedDlcSettings); } catch { }
                    }
                    if (!string.IsNullOrEmpty(tmpPath))
                    {
                        try { if (File.Exists(tmpPath)) File.Delete(tmpPath); } catch { }
                    }
                    Thread.CurrentThread.CurrentCulture = prevCulture;
                }
            }
        }

        sealed class SavedDlcMemState
        {
            public IDictionary SubCache;
            public Dictionary<string, bool> SubHadKey = new Dictionary<string, bool>(StringComparer.Ordinal);
            public Dictionary<string, bool> SubOldVal = new Dictionary<string, bool>(StringComparer.Ordinal);
            public IDictionary KppInts;
            public Dictionary<string, int> IntsOldVal = new Dictionary<string, int>(StringComparer.Ordinal);
            public bool HasChanges { get { return SubHadKey.Count > 0 || IntsOldVal.Count > 0; } }
        }

        // Pure in-memory temporary DLC override for starmap generation: never calls
        // DlcManager.SetContentSettingEnabled (which writes kplayerprefs.yaml & restarts App).
        static SavedDlcMemState ApplyTemporaryDlcSettings(string activeDlcCsv)
        {
            IDictionary subCache = s_fDlcSubscribedCache != null ? (s_fDlcSubscribedCache.GetValue(null) as IDictionary) : null;
            IDictionary kppInts = null;
            if (s_mKppGetInstance != null && s_pKppInts != null)
            {
                try
                {
                    object kpp = s_mKppGetInstance.Invoke(null, null);
                    if (kpp != null) kppInts = s_pKppInts.GetValue(kpp, null) as IDictionary;
                }
                catch { }
            }

            SavedDlcMemState state = new SavedDlcMemState { SubCache = subCache, KppInts = kppInts };
            try
            {
                HashSet<string> active = ParseDlcCsv(activeDlcCsv);
                string[] ids = { "EXPANSION1_ID", "DLC2_ID", "DLC3_ID", "DLC4_ID", "DLC5_ID" };
                for (int i = 0; i < ids.Length; i++)
                {
                    string id = ids[i];
                    bool target = active.Contains(id);
                    if (subCache != null)
                    {
                        bool had = subCache.Contains(id);
                        bool oldVal = had && Convert.ToBoolean(subCache[id]);
                        if (!had || oldVal != target)
                        {
                            state.SubHadKey[id] = had;
                            if (had) state.SubOldVal[id] = oldVal;
                            subCache[id] = target;
                        }
                    }
                    if (target && kppInts != null)
                    {
                        string prefKey = id + ".ENABLED";
                        if (kppInts.Contains(prefKey) && Convert.ToInt32(kppInts[prefKey]) == 0)
                        {
                            state.IntsOldVal[prefKey] = 0;
                            kppInts[prefKey] = 1;
                        }
                    }
                }
                return state;
            }
            catch
            {
                try { RestoreTemporaryDlcSettings(state); } catch { }
                throw;
            }
        }

        static void RestoreTemporaryDlcSettings(SavedDlcMemState state)
        {
            if (state == null) return;
            if (state.KppInts != null)
            {
                foreach (KeyValuePair<string, int> kv in state.IntsOldVal)
                {
                    try { state.KppInts[kv.Key] = kv.Value; }
                    catch { }
                }
            }
            if (state.SubCache != null)
            {
                foreach (KeyValuePair<string, bool> kv in state.SubHadKey)
                {
                    try
                    {
                        if (kv.Value) state.SubCache[kv.Key] = state.SubOldVal[kv.Key];
                        else state.SubCache.Remove(kv.Key);
                    }
                    catch { }
                }
            }
        }

        static string DescribeMissingStarmapApi()
        {
            StringBuilder sb = new StringBuilder();
            if (s_tClusterGen == null) sb.Append("cluster-type,");
            if (s_cClusterGen == null) sb.Append("cluster-ctor,");
            if (s_mClusterInitializeWorlds == null) sb.Append("initialize-worlds,");
            if (s_mClusterAssignLocations == null) sb.Append("assign-locations,");
            if (s_mClusterGetLayout == null) sb.Append("cluster-layout,");
            if (s_fClusterWorlds == null) sb.Append("cluster-worlds,");
            if (s_fClusterPoiLocations == null) sb.Append("cluster-pois,");
            if (s_fClusterPoiPlacements == null) sb.Append("cluster-poi-placements,");
            if (s_fClusterNumRings == null) sb.Append("cluster-rings,");
            if (s_mWgGetClusterLocation == null) sb.Append("world-cluster-location,");
            if (s_tDlcManager == null) sb.Append("dlc-type,");
            if (s_mDlcIsContentSettingEnabled == null) sb.Append("dlc-get,");
            if (s_fDlcSubscribedCache == null) sb.Append("dlc-subcache,");
            if (s_tAxialI == null) sb.Append("axial-type,");
            if (s_fAxialQ == null) sb.Append("axial-q,");
            if (s_fAxialR == null) sb.Append("axial-r,");
            if (s_tWorldPlacement == null) sb.Append("placement-type,");
            if (s_fWpWorld == null) sb.Append("placement-world,");
            if (s_fWpX == null) sb.Append("placement-x,");
            if (s_fWpY == null) sb.Append("placement-y,");
            if (s_fWpStart == null) sb.Append("placement-start,");
            if (s_mBestFitWorlds == null) sb.Append("best-fit,");
            if (sb.Length > 0) sb.Length--;
            return sb.ToString();
        }

        static string CleanCell(string s)
        {
            return (s ?? "").Replace('\t', ' ').Replace('\r', ' ').Replace('\n', ' ').Trim();
        }

        static string ResolveWorldName(object worldsObj, string worldId)
        {
            if (worldsObj == null || string.IsNullOrEmpty(worldId) || s_mScGetWorldData == null) return worldId;
            try
            {
                object world = s_mScGetWorldData.Invoke(worldsObj, new object[] { worldId });
                if (world == null) return worldId;
                PropertyInfo name = world.GetType().GetProperty("name", ALL);
                string key = name != null ? name.GetValue(world, null) as string : null;
                string localized = TryGetString(key);
                return !string.IsNullOrEmpty(localized) ? localized : worldId.Substring(worldId.LastIndexOf('/') + 1);
            }
            catch { return worldId; }
        }

        static string ResolvePoiName(string prefab)
        {
            string key = null;
            if (prefab.StartsWith("HarvestableSpacePOI_", StringComparison.Ordinal))
                key = "STRINGS.UI.SPACEDESTINATIONS.HARVESTABLE_POI." + prefab.Substring("HarvestableSpacePOI_".Length).ToUpperInvariant() + ".NAME";
            else if (prefab.StartsWith("ArtifactSpacePOI_", StringComparison.Ordinal))
                key = "STRINGS.UI.SPACEDESTINATIONS.ARTIFACT_POI." + prefab.Substring("ArtifactSpacePOI_".Length).ToUpperInvariant() + ".NAME";
            else if (string.Equals(prefab, "TemporalTear", StringComparison.OrdinalIgnoreCase))
                key = "STRINGS.UI.SPACEDESTINATIONS.WORMHOLE.NAME";
            string localized = TryGetString(key);
            return !string.IsNullOrEmpty(localized) ? localized : prefab;
        }

        sealed class BatchRule
        {
            public string PrefabId;
            public bool IsWildcard;
            public string WildCat;
            public bool CompareAtMost;
            public int MinCount;
            public int MaxDist;
            public float MinYieldGps;
            public byte MinGrade;
        }

        sealed class BatchPoi
        {
            public string PrefabId;
            public string Category;
            public int X;
            public int Y;
            public byte IsRandomGeyser;
            public GeyserPoolEntry PickedPoolEntry;
            public bool StatsComputed;
            public float AvgYieldGps;
            public byte Grade;
            public float Percentile;
        }

        static List<BatchRule> ParseBatchRules(string spec)
        {
            List<BatchRule> rules = new List<BatchRule>();
            if (string.IsNullOrEmpty(spec)) return rules;
            string[] items = spec.Split(';');
            for (int i = 0; i < items.Length; i++)
            {
                string item = items[i].Trim();
                if (item.Length == 0) continue;
                string[] seg = item.Split('~');
                if (seg.Length < 6) continue;
                string pid = seg[0].Trim();
                if (pid.Length == 0) continue;
                bool atMost = seg[1].Trim() == "1";
                int minCount = 1, maxDist = 0;
                float minYield = 0f;
                byte minGrade = 0;
                int.TryParse(seg[2].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out minCount);
                int.TryParse(seg[3].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out maxDist);
                float.TryParse(seg[4].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out minYield);
                byte.TryParse(seg[5].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out minGrade);
                if (minGrade > 0) minYield = 0f;
                bool wild = pid.StartsWith("@", StringComparison.Ordinal);
                rules.Add(new BatchRule
                {
                    PrefabId = pid,
                    IsWildcard = wild,
                    WildCat = wild ? pid.Substring(1) : null,
                    CompareAtMost = atMost,
                    MinCount = minCount,
                    MaxDist = maxDist,
                    MinYieldGps = minYield,
                    MinGrade = minGrade
                });
            }
            return rules;
        }

        static string RunBatchPoi(
            string clusterPath,
            string worldIndexStr,
            string activeDlcCsv,
            string storyArg,
            string mixingCode,
            string rulesSpec,
            string seedsCsv,
            string recordOutPath)
        {
            int worldIndex;
            if (!int.TryParse(worldIndexStr, NumberStyles.Integer, CultureInfo.InvariantCulture, out worldIndex) || worldIndex < 0)
                return "ERR bad-world-index";
            List<BatchRule> rules = ParseBatchRules(rulesSpec);
            if (rules.Count == 0) return "ERR batch-fallback";
            return RunPoiBatchCore(
                clusterPath, new int[] { worldIndex }, activeDlcCsv, storyArg, mixingCode,
                rules, seedsCsv, recordOutPath, false);
        }

        static string RunMineBatch(
            string clusterPath,
            string worldIndicesCsv,
            string activeDlcCsv,
            string storyArg,
            string seedsCsv,
            string outPath)
        {
            if (string.IsNullOrEmpty(outPath)) return "ERR bad-mine-out";
            List<int> wIndices = new List<int>();
            string[] wParts = (worldIndicesCsv ?? "").Split(',');
            for (int i = 0; i < wParts.Length; i++)
            {
                int wi;
                if (int.TryParse(wParts[i].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out wi) && wi >= 0 && !wIndices.Contains(wi))
                    wIndices.Add(wi);
            }
            if (wIndices.Count == 0) return "ERR bad-world-index";
            return RunPoiBatchCore(
                clusterPath, wIndices.ToArray(), activeDlcCsv, storyArg, "",
                null, seedsCsv, outPath, true);
        }

        static string RunPoiBatchCore(
            string clusterPath,
            int[] worldIndices,
            string activeDlcCsv,
            string storyArg,
            string mixingCode,
            List<BatchRule> rules,
            string seedsCsv,
            string recordOutPath,
            bool mineMode)
        {
            if (worldIndices == null || worldIndices.Length == 0)
                return "ERR bad-world-index";
            if (!mineMode && (rules == null || rules.Count == 0))
                return "ERR batch-fallback";
            if (string.IsNullOrEmpty(seedsCsv))
                return mineMode ? "ERR bad-mine-seeds" : "ERR batch-fallback";

            string[] seedStrs = seedsCsv.Split(',');
            List<int> candSeeds = new List<int>(seedStrs.Length);
            for (int i = 0; i < seedStrs.Length; i++)
            {
                int s;
                if (int.TryParse(seedStrs[i].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out s) && s > 0)
                    candSeeds.Add(s);
            }
            if (candSeeds.Count == 0)
                return mineMode ? "ERR bad-mine-seeds" : "ERR batch-fallback";

            lock (s_lock)
            {
                CultureInfo prevCulture = Thread.CurrentThread.CurrentCulture;
                object cgs = null;
                string prevStoryCode = null;
                string prevMixingCode = null;
                bool touchedStoryCode = false;
                bool touchedMixingCode = false;
                try
                {
                    Thread.CurrentThread.CurrentCulture = CultureInfo.InvariantCulture;
                    string initErr;
                    if (!InitReflection(out initErr)) return "ERR " + initErr;
                    if (!s_isHeadlessWorker && s_fWorldInst != null && s_fWorldInst.GetValue(null) != null)
                        return "ERR in-save-disabled";
                    if (s_fWorldInst != null && s_fWorldInst.GetValue(null) != null)
                        return mineMode ? "ERR in-save-disabled" : "ERR batch-fallback";

                    if (s_mWgGenLayout == null || s_fWgMyRandom == null || s_fWgPoiBounds == null ||
                        s_mTsDetermineTemplates == null || s_fTspPos == null || s_fTspContainer == null ||
                        s_tTemplateContainer == null || s_pPrefabId == null || s_pPrefabX == null || s_pPrefabY == null)
                        return mineMode ? "ERR missing-fastpoi-api" : "ERR batch-fallback";

                    if (!IsSettingsCachePopulated())
                        s_mWgLoadSettingsInternal.Invoke(null, new object[] { true, false });

                    bool tcInitted = false;
                    if (s_pTcInitted != null) tcInitted = (bool)s_pTcInitted.GetValue(null, null);
                    else if (s_fTcInitted != null) tcInitted = (bool)s_fTcInitted.GetValue(null);
                    if (!tcInitted)
                        s_mTcInit.Invoke(null, null);

                    if (s_fWgVoidElem.GetValue(null) == null)
                        s_mWgSetupDefaultElems.Invoke(null, null);

                    object clusterLayoutsObj = s_fScClusters.GetValue(null);
                    if (clusterLayoutsObj == null) return "ERR no-clusterlayouts";

                    object layoutObj = s_mScGetClusterData.Invoke(clusterLayoutsObj, new object[] { clusterPath });
                    if (layoutObj == null) layoutObj = FindClusterFallback(clusterLayoutsObj, clusterPath);
                    if (layoutObj == null) return "ERR unknown-cluster:" + clusterPath;

                    cgs = GetCustomGameSettingsInstance();
                    if (cgs != null)
                    {
                        if (storyArg.StartsWith("CODE:", StringComparison.OrdinalIgnoreCase) &&
                            s_mCgsGetStoryCode != null && s_mCgsParseStoryCode != null)
                        {
                            prevStoryCode = s_mCgsGetStoryCode.Invoke(cgs, null) as string;
                            string targetStoryCode = storyArg.Substring(5).Trim();
                            if (!string.IsNullOrEmpty(targetStoryCode) && !string.Equals(targetStoryCode, prevStoryCode, StringComparison.Ordinal))
                            {
                                s_mCgsParseStoryCode.Invoke(cgs, new object[] { targetStoryCode });
                                touchedStoryCode = true;
                            }
                        }
                        if (!string.IsNullOrEmpty(mixingCode) &&
                            s_mCgsGetMixCode != null && s_mCgsParseMixCode != null)
                        {
                            prevMixingCode = s_mCgsGetMixCode.Invoke(cgs, null) as string;
                            if (!string.Equals(mixingCode, prevMixingCode, StringComparison.Ordinal))
                            {
                                s_mCgsParseMixCode.Invoke(cgs, new object[] { mixingCode });
                                touchedMixingCode = true;
                            }
                        }
                        if (!mineMode && s_mCgsGetActiveWorldMix != null)
                        {
                            try
                            {
                                IList activeMix = s_mCgsGetActiveWorldMix.Invoke(cgs, null) as IList;
                                if (activeMix != null && activeMix.Count > 0)
                                    return "ERR batch-fallback";
                            }
                            catch { }
                        }
                    }

                    Type tLayout = layoutObj.GetType();
                    IList placements = tLayout.GetProperty("worldPlacements", ALL).GetValue(layoutObj, null) as IList;
                    if (placements == null) return "ERR empty-placements";
                    for (int wi = 0; wi < worldIndices.Length; wi++)
                    {
                        if (worldIndices[wi] < 0 || worldIndices[wi] >= placements.Count)
                            return "ERR bad-world-idx:" + worldIndices[wi];
                    }

                    int startWorldIndex = (int)tLayout.GetProperty("startWorldIndex", ALL).GetValue(layoutObj, null);
                    object worldsObj = s_fScWorlds.GetValue(null);

                    int savedGridW = (int)s_fGridW.GetValue(null);
                    int savedGridH = (int)s_fGridH.GetValue(null);
                    int savedGridC = (int)s_fGridC.GetValue(null);
                    float savedGridWm = s_fGridWm != null ? (float)s_fGridWm.GetValue(null) : 0f;
                    float savedGridHm = s_fGridHm != null ? (float)s_fGridHm.GetValue(null) : 0f;
                    float savedGridCellSize = s_fGridCellSize != null ? (float)s_fGridCellSize.GetValue(null) : 1f;
                    float savedGridHalfCellSize = s_fGridHalfCellSize != null ? (float)s_fGridHalfCellSize.GetValue(null) : 0.5f;

                    SavedPlacementState[] savedPlacements = new SavedPlacementState[placements.Count];
                    Type tWp = placements[0].GetType();
                    FieldInfo fWpX = tWp.GetField("<x>k__BackingField", ALL);
                    FieldInfo fWpY = tWp.GetField("<y>k__BackingField", ALL);
                    FieldInfo fWpW = tWp.GetField("<width>k__BackingField", ALL);
                    FieldInfo fWpH = tWp.GetField("<height>k__BackingField", ALL);
                    FieldInfo fWpStart = tWp.GetField("<startWorld>k__BackingField", ALL);
                    PropertyInfo pWpWorld = tWp.GetProperty("world", ALL);
                    MethodInfo mWpSetSize = tWp.GetMethod("SetSize", ALL);

                    for (int i = 0; i < placements.Count; i++)
                    {
                        object wp = placements[i];
                        savedPlacements[i] = new SavedPlacementState
                        {
                            WorldPath = pWpWorld.GetValue(wp, null) as string,
                            X = (int)fWpX.GetValue(wp),
                            Y = (int)fWpY.GetValue(wp),
                            W = (int)fWpW.GetValue(wp),
                            H = (int)fWpH.GetValue(wp),
                            StartWorld = (bool)fWpStart.GetValue(wp)
                        };
                        string wid = savedPlacements[i].WorldPath;
                        object wData = s_mScGetWorldData.Invoke(worldsObj, new object[] { wid });
                        object wSize = wData.GetType().GetProperty("worldsize", ALL).GetValue(wData, null);
                        mWpSetSize.Invoke(wp, new object[] { wSize });
                        fWpStart.SetValue(wp, i == startWorldIndex);
                    }

                    s_mBestFitWorlds.Invoke(null, new object[] { placements, false });

                    List<string> storyTraits = BuildStoryTraitList(storyArg);
                    CachedGeyserPool pool = GetOrBuildGeyserPool(activeDlcCsv);
                    List<GeyserPoolEntry> geyserPool = pool.GenericPool;
                    Dictionary<string, GeyserPoolEntry> allByPrefab = pool.AllByPrefab;
                    Dictionary<string, GeyserPoolEntry> allByRaw = pool.AllByRaw;

                    bool prevKcrIgnoreAll = false, hasKcrIgnoreAll = false;
                    bool prevDebugDisabled = false, hasDebugDisabled = false;
                    int checkedCount = 0;
                    int skippedCount = 0;

                    try
                    {
                        if (s_fKcrIgnoreAll != null && s_fKcrIgnoreAll.IsStatic)
                        {
                            try { prevKcrIgnoreAll = (bool)s_fKcrIgnoreAll.GetValue(null); hasKcrIgnoreAll = true; s_fKcrIgnoreAll.SetValue(null, true); } catch { }
                        }
                        if (s_fDebugLoggingDisabled != null && s_fDebugLoggingDisabled.IsStatic)
                        {
                            try { prevDebugDisabled = (bool)s_fDebugLoggingDisabled.GetValue(null); hasDebugDisabled = true; s_fDebugLoggingDisabled.SetValue(null, true); } catch { }
                        }

                        Type tWorldTrait = s_asmFp.GetType("ProcGen.WorldTrait", true);
                        Type tPlacedStories = typeof(List<>).MakeGenericType(tWorldTrait);
                        MethodInfo mGetBoolSetting = null;
                        FieldInfo fDataWorld = null, fDataLayout = null, fDataTerrainCells = null;
                        MethodInfo mWlGetStart = null;
                        List<BatchPoi> tmpPois = new List<BatchPoi>(32);
                        HashSet<string> dedup = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                        HashSet<int> borderCells = new HashSet<int>();
                        bool doRecord = !string.IsNullOrEmpty(recordOutPath);
                        StringBuilder recSb = doRecord ? new StringBuilder(mineMode ? 4096 : 2048) : null;

                        for (int wi = 0; wi < worldIndices.Length; wi++)
                        {
                            int worldIndex = worldIndices[wi];
                            object targetWp = placements[worldIndex];
                            int wpX = (int)fWpX.GetValue(targetWp);
                            int wpY = (int)fWpY.GetValue(targetWp);
                            string targetWorldId = pWpWorld.GetValue(targetWp, null) as string;
                            object targetWorld = s_mScGetWorldData.Invoke(worldsObj, new object[] { targetWorldId });
                            try
                            {
                                PropertyInfo pMod = targetWorld.GetType().GetProperty("modifyLayoutTags", ALL);
                                if (pMod != null)
                                {
                                    IList modRules = pMod.GetValue(targetWorld, null) as IList;
                                    if (modRules != null && modRules.Count > 0 && !CanApplyModifyLayoutTags())
                                        return mineMode ? "ERR missing-modify-layout-api" : "ERR batch-fallback";
                                }
                            }
                            catch { }

                            Type tWorldDef = targetWorld.GetType();
                            object targetSize = tWorldDef.GetProperty("worldsize", ALL).GetValue(targetWorld, null);
                            int sizeX = (int)s_fV2ix.GetValue(targetSize);
                            int sizeY = (int)s_fV2iy.GetValue(targetSize);
                            int hiddenY = (int)tWorldDef.GetProperty("hiddenY", ALL).GetValue(targetWorld, null);
                            bool isStart = (worldIndex == startWorldIndex);
                            object posObj = s_cVector2I.Invoke(new object[] { wpX, wpY });

                            s_fGridW.SetValue(null, sizeX);
                            s_fGridH.SetValue(null, sizeY);
                            s_fGridC.SetValue(null, sizeX * sizeY);
                            if (s_fGridWm != null) s_fGridWm.SetValue(null, (float)sizeX);
                            if (s_fGridHm != null) s_fGridHm.SetValue(null, (float)sizeY);
                            if (s_fGridCellSize != null) s_fGridCellSize.SetValue(null, 1f);
                            if (s_fGridHalfCellSize != null) s_fGridHalfCellSize.SetValue(null, 0.5f);

                            for (int ci = 0; ci < candSeeds.Count; ci++)
                            {
                                int candSeed = candSeeds[ci];
                                int geyserGlobalSeed = unchecked(candSeed + Math.Max(0, placements.Count - 1));
                                int wSeed = unchecked(candSeed + worldIndex);

                                List<string> chosenTraits;
                                object wg;
                                bool okLayout;
                                try
                                {
                                    chosenTraits = s_mScGetRandomTraits.Invoke(null, new object[] { wSeed, targetWorld }) as List<string>;
                                    if (chosenTraits == null) chosenTraits = new List<string>();

                                    wg = s_cWg4.Invoke(new object[] { targetWorldId, chosenTraits, storyTraits, false });
                                    s_mWgSetSize.Invoke(wg, new object[] { sizeX, sizeY });
                                    s_mWgSetPos.Invoke(wg, new object[] { posObj });
                                    s_mWgSetHiddenY.Invoke(wg, new object[] { hiddenY });
                                    if (s_fWgIsStarting != null) s_fWgIsStarting.SetValue(wg, isStart);

                                    s_lastGenError = null;
                                    s_mWgInitialise.Invoke(wg, new object[] { s_progressCb, s_errorCb, wSeed, wSeed, wSeed, wSeed, false, false });

                                    okLayout = (bool)s_mWgGenLayout.Invoke(wg, new object[] { s_progressCb });
                                }
                                catch
                                {
                                    skippedCount++;
                                    if (doRecord) recSb.Append("BAD\t").Append(candSeed.ToString(CultureInfo.InvariantCulture)).Append('\t').Append(worldIndex.ToString(CultureInfo.InvariantCulture)).Append("\tlayout-exc\n");
                                    continue;
                                }
                                if (!okLayout)
                                {
                                    skippedCount++;
                                    if (doRecord) recSb.Append("BAD\t").Append(candSeed.ToString(CultureInfo.InvariantCulture)).Append('\t').Append(worldIndex.ToString(CultureInfo.InvariantCulture)).Append("\tlayout-failed\n");
                                    continue;
                                }

                                s_mWgFinalizeStart.Invoke(wg, null);

                                object wgData = s_pWgData.GetValue(wg, null);
                                object wgSettings = s_pWgSettings.GetValue(wg, null);
                                object poiBounds = Activator.CreateInstance(s_fWgPoiBounds.FieldType);
                                s_fWgPoiBounds.SetValue(wg, poiBounds);

                                bool drawBorder = false;
                                if (wgSettings != null)
                                {
                                    if (mGetBoolSetting == null)
                                        mGetBoolSetting = wgSettings.GetType().GetMethod("GetBoolSetting", ALL, null, new Type[] { typeof(string) }, null);
                                    if (mGetBoolSetting != null)
                                        try { drawBorder = (bool)mGetBoolSetting.Invoke(wgSettings, new object[] { "DrawWorldBorder" }); } catch { }
                                }

                                if (drawBorder && s_mWgDrawWorldBorder != null && s_cSeededRandomInt != null && s_mSimDataInit != null)
                                {
                                    PrepareFastSimDataForBorder(sizeX * sizeY);
                                    if (fDataWorld == null) fDataWorld = wgData.GetType().GetField("world", ALL);
                                    object chunkWorld = fDataWorld.GetValue(wgData);
                                    object borderRng = s_cSeededRandomInt.Invoke(new object[] { 0 });
                                    borderCells.Clear();
                                    object[] bArgs = new object[] { s_cachedSimData, chunkWorld, borderRng, borderCells, poiBounds, s_progressCb };
                                    s_mWgDrawWorldBorder.Invoke(wg, bArgs);
                                    poiBounds = bArgs[4];
                                    s_fWgPoiBounds.SetValue(wg, poiBounds);
                                }

                                int baseStartX = sizeX / 2, baseStartY = sizeY / 2;
                                if (fDataLayout == null) fDataLayout = wgData.GetType().GetField("worldLayout", ALL);
                                object worldLayout = fDataLayout != null ? fDataLayout.GetValue(wgData) : null;
                                if (worldLayout != null)
                                {
                                    if (mWlGetStart == null) mWlGetStart = worldLayout.GetType().GetMethod("GetStartLocation", ALL);
                                    if (mWlGetStart != null)
                                    {
                                        object startPos = mWlGetStart.Invoke(worldLayout, null);
                                        if (startPos != null)
                                        {
                                            baseStartX = (int)s_fV2ix.GetValue(startPos);
                                            baseStartY = (int)s_fV2iy.GetValue(startPos);
                                        }
                                    }
                                }

                                if (fDataTerrainCells == null) fDataTerrainCells = wgData.GetType().GetField("terrainCells", ALL);
                                IList terrainCells = fDataTerrainCells.GetValue(wgData) as IList;
                                ApplyModifyLayoutTags(targetWorld, terrainCells);

                                object myRandom = s_fWgMyRandom.GetValue(wg);
                                object placedStories = Activator.CreateInstance(tPlacedStories);
                                object[] tsArgs = new object[] { wgSettings, terrainCells, myRandom, poiBounds, false, placedStories, s_progressCb };

                                IList spawners = null;
                                try
                                {
                                    spawners = s_mTsDetermineTemplates.Invoke(null, tsArgs) as IList;
                                }
                                catch
                                {
                                    skippedCount++;
                                    if (doRecord) recSb.Append("BAD\t").Append(candSeed.ToString(CultureInfo.InvariantCulture)).Append('\t').Append(worldIndex.ToString(CultureInfo.InvariantCulture)).Append("\ttemplate-exc\n");
                                    continue;
                                }
                                if (spawners == null)
                                {
                                    skippedCount++;
                                    if (doRecord) recSb.Append("BAD\t").Append(candSeed.ToString(CultureInfo.InvariantCulture)).Append('\t').Append(worldIndex.ToString(CultureInfo.InvariantCulture)).Append("\ttemplate-null\n");
                                    continue;
                                }

                                checkedCount++;

                                // Direct in-memory spawner scan (zero PlaceTemplateSpawners / Strings.TryGet / disk I/O)
                                tmpPois.Clear();
                                dedup.Clear();
                                for (int si = 0; si < spawners.Count; si++)
                                {
                                    object sp = spawners[si];
                                    object spPos = s_fTspPos.GetValue(sp);
                                    object spCont = s_fTspContainer.GetValue(sp);
                                    if (spPos == null || spCont == null) continue;
                                    int posX = (int)s_fV2ix.GetValue(spPos);
                                    int posY = (int)s_fV2iy.GetValue(spPos);

                                    for (int li = 0; li < 3; li++)
                                    {
                                        PropertyInfo pList = li == 0 ? s_pTcBuildings : (li == 1 ? s_pTcOtherEntities : s_pTcPickupables);
                                        IList pfs = pList != null ? (pList.GetValue(spCont, null) as IList) : null;
                                        if (pfs == null) continue;
                                        for (int pi = 0; pi < pfs.Count; pi++)
                                        {
                                            object pf = pfs[pi];
                                            string id = s_pPrefabId.GetValue(pf, null) as string;
                                            if (string.IsNullOrEmpty(id)) continue;
                                            int absX = posX + (int)s_pPrefabX.GetValue(pf, null);
                                            int absY = posY + (int)s_pPrefabY.GetValue(pf, null);

                                            byte isRand = 0;
                                            GeyserPoolEntry pickedPoolEntry = null;
                                            if (string.Equals(id, "GeyserGeneric", StringComparison.Ordinal))
                                            {
                                                if (geyserPool.Count > 0)
                                                {
                                                    int gSeed = unchecked(geyserGlobalSeed + (wpX + absX) + (wpY + absY));
                                                    object pk = s_cKRandomInt.Invoke(new object[] { gSeed });
                                                    int pick = (int)s_mKRandomNext2.Invoke(pk, new object[] { 0, geyserPool.Count });
                                                    if (pick >= 0 && pick < geyserPool.Count)
                                                    {
                                                        pickedPoolEntry = geyserPool[pick];
                                                        id = pickedPoolEntry.PrefabId;
                                                    }
                                                }
                                                isRand = 1;
                                            }

                                            string cat = ClassifyPoi(id);
                                            if (cat == null) continue;
                                            if (string.Equals(id, "Headquarters", StringComparison.Ordinal))
                                            {
                                                baseStartX = absX;
                                                baseStartY = absY;
                                            }
                                            string dkey = id + "@" + absX + "," + absY;
                                            if (!dedup.Add(dkey)) continue;

                                            tmpPois.Add(new BatchPoi
                                            {
                                                PrefabId = id,
                                                Category = cat,
                                                X = absX,
                                                Y = absY,
                                                IsRandomGeyser = isRand,
                                                PickedPoolEntry = pickedPoolEntry
                                            });
                                        }
                                    }
                                }

                                bool isMatch = !mineMode && MatchesAllBatchRules(tmpPois, rules, baseStartX, baseStartY, geyserGlobalSeed, wpX, wpY, allByPrefab, allByRaw);

                                if (doRecord)
                                {
                                    recSb.Append(candSeed.ToString(CultureInfo.InvariantCulture)).Append('\t')
                                         .Append(worldIndex.ToString(CultureInfo.InvariantCulture)).Append('\t')
                                         .Append(targetWorldId ?? "").Append('\t')
                                         .Append(chosenTraits.Count > 0 ? string.Join(",", chosenTraits.ToArray()) : "").Append('\t');
                                    bool firstPoi = true;
                                    for (int pi = 0; pi < tmpPois.Count; pi++)
                                    {
                                        BatchPoi bp = tmpPois[pi];
                                        if (bp.Category == "start") continue;
                                        EnsureBatchPoiStats(bp, geyserGlobalSeed, wpX, wpY, allByPrefab, allByRaw);
                                        int dx = bp.X - baseStartX;
                                        int dy = bp.Y - baseStartY;
                                        int dist = (int)Math.Round(Math.Sqrt(dx * dx + dy * dy));
                                        if (!firstPoi) recSb.Append(';');
                                        firstPoi = false;
                                        recSb.Append(bp.PrefabId ?? "").Append('~')
                                             .Append(bp.Category ?? "").Append('~')
                                             .Append(bp.X.ToString(CultureInfo.InvariantCulture)).Append('~')
                                             .Append(bp.Y.ToString(CultureInfo.InvariantCulture)).Append('~')
                                             .Append(dist.ToString(CultureInfo.InvariantCulture)).Append('~')
                                             .Append(bp.AvgYieldGps.ToString("0.##", CultureInfo.InvariantCulture)).Append('~')
                                             .Append(bp.Grade.ToString(CultureInfo.InvariantCulture)).Append('~')
                                             .Append(bp.Percentile.ToString("0.#", CultureInfo.InvariantCulture));
                                    }
                                    recSb.Append('\n');
                                }

                                if (isMatch)
                                {
                                    FlushBatchRecordFile(recordOutPath, recSb);
                                    return string.Format(CultureInfo.InvariantCulture,
                                        "OK bmatch:{0}|{1}|{2}", candSeed, checkedCount, skippedCount);
                                }
                            }
                        }

                        if (mineMode)
                        {
                            WriteBatchRecordFileAtomic(recordOutPath, recSb);
                            return string.Format(CultureInfo.InvariantCulture,
                                "OK mine:{0}|{1}", checkedCount, skippedCount);
                        }
                        FlushBatchRecordFile(recordOutPath, recSb);
                        return string.Format(CultureInfo.InvariantCulture,
                            "OK bmiss:0|{0}|{1}", checkedCount, skippedCount);
                    }
                    finally
                    {
                        if (hasDebugDisabled && s_fDebugLoggingDisabled != null)
                            try { s_fDebugLoggingDisabled.SetValue(null, prevDebugDisabled); } catch { }
                        if (hasKcrIgnoreAll && s_fKcrIgnoreAll != null)
                            try { s_fKcrIgnoreAll.SetValue(null, prevKcrIgnoreAll); } catch { }

                        for (int i = 0; i < placements.Count; i++)
                        {
                            object wp = placements[i];
                            if (!string.IsNullOrEmpty(savedPlacements[i].WorldPath))
                                pWpWorld.SetValue(wp, savedPlacements[i].WorldPath, null);
                            fWpX.SetValue(wp, savedPlacements[i].X);
                            fWpY.SetValue(wp, savedPlacements[i].Y);
                            fWpW.SetValue(wp, savedPlacements[i].W);
                            fWpH.SetValue(wp, savedPlacements[i].H);
                            fWpStart.SetValue(wp, savedPlacements[i].StartWorld);
                        }
                        s_fGridW.SetValue(null, savedGridW);
                        s_fGridH.SetValue(null, savedGridH);
                        s_fGridC.SetValue(null, savedGridC);
                        if (s_fGridWm != null) s_fGridWm.SetValue(null, savedGridWm);
                        if (s_fGridHm != null) s_fGridHm.SetValue(null, savedGridHm);
                        if (s_fGridCellSize != null) s_fGridCellSize.SetValue(null, savedGridCellSize);
                        if (s_fGridHalfCellSize != null) s_fGridHalfCellSize.SetValue(null, savedGridHalfCellSize);
                    }
                }
                catch
                {
                    return mineMode ? "ERR mine-exc" : "ERR batch-fallback";
                }
                finally
                {
                    if (cgs != null)
                    {
                        if (touchedStoryCode && s_mCgsParseStoryCode != null)
                            try { s_mCgsParseStoryCode.Invoke(cgs, new object[] { prevStoryCode ?? "" }); } catch { }
                        if (touchedMixingCode && s_mCgsParseMixCode != null)
                            try { s_mCgsParseMixCode.Invoke(cgs, new object[] { prevMixingCode ?? "" }); } catch { }
                    }
                    Thread.CurrentThread.CurrentCulture = prevCulture;
                }
            }
        }

        static bool MatchesAllBatchRules(
            List<BatchPoi> pois,
            List<BatchRule> rules,
            int baseStartX,
            int baseStartY,
            int candSeed,
            int wpX,
            int wpY,
            Dictionary<string, GeyserPoolEntry> allByPrefab,
            Dictionary<string, GeyserPoolEntry> allByRaw)
        {
            for (int ri = 0; ri < rules.Count; ri++)
            {
                BatchRule r = rules[ri];
                int cnt = 0;
                for (int pi = 0; pi < pois.Count; pi++)
                {
                    BatchPoi p = pois[pi];
                    if (r.IsWildcard)
                    {
                        if (!string.Equals(p.Category, r.WildCat, StringComparison.OrdinalIgnoreCase)) continue;
                    }
                    else
                    {
                        if (!string.Equals(p.PrefabId, r.PrefabId, StringComparison.OrdinalIgnoreCase)) continue;
                    }
                    if (r.MaxDist > 0)
                    {
                        int dx = p.X - baseStartX;
                        int dy = p.Y - baseStartY;
                        int dist = (int)Math.Round(Math.Sqrt(dx * dx + dy * dy));
                        if (dist > r.MaxDist) continue;
                    }
                    if (r.MinYieldGps > 0f || r.MinGrade > 0)
                    {
                        EnsureBatchPoiStats(p, candSeed, wpX, wpY, allByPrefab, allByRaw);
                        if (p.Grade == 0) continue;
                        if (r.MinYieldGps > 0f && p.AvgYieldGps < r.MinYieldGps) continue;
                        if (r.MinGrade > 0 && p.Grade > r.MinGrade) continue;
                    }
                    cnt++;
                }
                if (r.CompareAtMost ? (cnt > r.MinCount) : (cnt < r.MinCount))
                    return false;
            }
            return true;
        }

        static void EnsureBatchPoiStats(
            BatchPoi p,
            int candSeed,
            int wpX,
            int wpY,
            Dictionary<string, GeyserPoolEntry> allByPrefab,
            Dictionary<string, GeyserPoolEntry> allByRaw)
        {
            if (p.StatsComputed) return;
            p.StatsComputed = true;
            if (p.Category != "water_geyser" && p.Category != "gas_geyser" &&
                p.Category != "metal_volcano" && p.Category != "volcano")
                return;

            object gtHash = null, gtObj = null;
            float pMin = 0f, pMax = 1f;
            if (p.IsRandomGeyser == 1 && p.PickedPoolEntry != null && p.PickedPoolEntry.GeyserTypeObj != null)
            {
                gtObj = p.PickedPoolEntry.GeyserTypeObj;
                gtHash = s_fGtIdHash.GetValue(gtObj);
            }
            else if (!TryResolveFixedGeyserPreset(p.PrefabId, allByPrefab, allByRaw, out gtHash, out gtObj, out pMin, out pMax))
            {
                return;
            }

            int gSeed2 = unchecked(candSeed + (wpX + p.X) + (wpY + p.Y));
            object krandStats = s_cKRandomInt.Invoke(new object[] { gSeed2 });
            PoiOut tmp = new PoiOut { X = p.X, Y = p.Y };
            PopulateGeyserStats(tmp, krandStats, gtHash, gtObj, pMin, pMax);
            if (tmp.HasGeyserStats == 1)
            {
                p.AvgYieldGps = tmp.AvgYieldGps;
                p.Grade = tmp.Grade;
                p.Percentile = tmp.Percentile;
            }
        }

        static void FlushBatchRecordFile(string path, StringBuilder sb)
        {
            if (string.IsNullOrEmpty(path) || sb == null || sb.Length == 0) return;
            try
            {
                File.AppendAllText(path, sb.ToString(), new UTF8Encoding(false));
            }
            catch { }
        }

        static void WriteBatchRecordFileAtomic(string path, StringBuilder sb)
        {
            if (string.IsNullOrEmpty(path)) return;
            string dir = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                Directory.CreateDirectory(dir);
            string tmp = path + ".tmp";
            File.WriteAllText(tmp, sb != null ? sb.ToString() : "", new UTF8Encoding(false));
            if (File.Exists(path)) File.Delete(path);
            File.Move(tmp, path);
        }

        static string SanitizeSingleLine(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            string clean = s.Replace('\r', ' ').Replace('\n', ' ').Trim();
            while (clean.Contains("  "))
                clean = clean.Replace("  ", " ");
            if (clean.Length > 240)
                clean = clean.Substring(0, 240) + "...";
            return clean;
        }

        static void AddRangeSafe(IList dst, IEnumerable src)
        {
            if (dst == null || src == null) return;
            foreach (object item in src) dst.Add(item);
        }

        static void TruncateList(IList list, int origCount)
        {
            if (list == null || origCount < 0) return;
            try
            {
                while (list.Count > origCount)
                    list.RemoveAt(list.Count - 1);
            }
            catch { }
        }

        static object FindClusterFallback(object clusterLayoutsObj, string target)
        {
            IDictionary dict = clusterLayoutsObj.GetType().GetField("clusterCache", ALL).GetValue(clusterLayoutsObj) as IDictionary;
            if (dict == null) return null;
            foreach (DictionaryEntry de in dict)
            {
                string key = de.Key as string;
                if (string.Equals(key, target, StringComparison.OrdinalIgnoreCase))
                    return de.Value;
            }
            return null;
        }

        static string NormalizeStoryTraitKey(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            string clean = s.Trim();
            if (clean.Length == 0) return "";
            if (clean.IndexOf('/') >= 0) return clean;
            if (string.Equals(clean, "CreatureManipulator", StringComparison.OrdinalIgnoreCase))
                return "storytraits/CritterManipulator";
            return "storytraits/" + clean;
        }

        static List<string> BuildStoryTraitList(string storyArg)
        {
            List<string> list = new List<string>();
            if (!string.IsNullOrEmpty(storyArg) && !storyArg.StartsWith("CODE:", StringComparison.OrdinalIgnoreCase))
            {
                string[] parts = storyArg.Split(',');
                for (int i = 0; i < parts.Length; i++)
                {
                    string s = NormalizeStoryTraitKey(parts[i]);
                    if (s.Length > 0) list.Add(s);
                }
                return list;
            }
            try
            {
                object cgs = GetCustomGameSettingsInstance();
                Type tDb = s_asmCs.GetType("Db", false);
                if (cgs != null && tDb != null)
                {
                    MethodInfo mDbGet = tDb.GetMethod("Get", ALL);
                    object db = mDbGet != null ? mDbGet.Invoke(null, null) : null;
                    if (db != null && s_mCgsGetStories != null)
                    {
                        IEnumerable stories = s_mCgsGetStories.Invoke(cgs, null) as IEnumerable;
                        object storiesDb = tDb.GetField("Stories", ALL).GetValue(db);
                        MethodInfo mGetStory = storiesDb != null ? storiesDb.GetType().GetMethod("Get", ALL, null, new Type[] { typeof(string) }, null) : null;
                        if (stories != null && mGetStory != null)
                        {
                            foreach (object sid in stories)
                            {
                                object st = mGetStory.Invoke(storiesDb, new object[] { sid as string });
                                if (st != null)
                                {
                                    string key = st.GetType().GetField("worldgenStoryTraitKey", ALL).GetValue(st) as string;
                                    if (!string.IsNullOrEmpty(key)) list.Add(key);
                                }
                            }
                        }
                    }
                }
            }
            catch { }
            return list;
        }

        static string ResolveWorldDisplayName(object worldObj, string worldId)
        {
            try
            {
                string nameKey = worldObj.GetType().GetProperty("name", ALL).GetValue(worldObj, null) as string;
                string loc = TryGetString(nameKey);
                if (!string.IsNullOrEmpty(loc)) return CleanRichText(loc);
            }
            catch { }
            int slash = worldId != null ? worldId.LastIndexOf('/') : -1;
            return slash >= 0 ? worldId.Substring(slash + 1) : (worldId ?? "");
        }

        static string FormatTraitsSummary(List<string> traitIds)
        {
            if (traitIds == null || traitIds.Count == 0) return "";
            List<string> names = new List<string>(traitIds.Count);
            MethodInfo mGetTrait = s_tSettingsCache.GetMethod("GetCachedWorldTrait", ALL, null, new Type[] { typeof(string), typeof(bool) }, null);
            for (int i = 0; i < traitIds.Count; i++)
            {
                string id = traitIds[i];
                string disp = id;
                try
                {
                    if (mGetTrait != null)
                    {
                        object wt = mGetTrait.Invoke(null, new object[] { id, false });
                        if (wt != null)
                        {
                            string nk = wt.GetType().GetProperty("name", ALL).GetValue(wt, null) as string;
                            string tr = TryGetString(nk);
                            if (!string.IsNullOrEmpty(tr)) disp = CleanRichText(tr);
                        }
                    }
                }
                catch { }
                names.Add(disp);
            }
            return string.Join("、", names.ToArray());
        }

        static byte[] RasterizeBiomes(object wg, object wgData, int w, int h, int wpX, int wpY)
        {
            byte[] grid = new byte[w * h];
            for (int i = 0; i < grid.Length; i++) grid[i] = 255;
            if (wgData == null) return grid;

            if (s_fWgOverworldCells == null)
                s_fWgOverworldCells = wgData.GetType().GetField("overworldCells", ALL);
            IList ovCells = s_fWgOverworldCells != null ? (s_fWgOverworldCells.GetValue(wgData) as IList) : null;
            if (ovCells == null || ovCells.Count == 0) return grid;

            object wgSettings = s_pWgSettings != null ? s_pWgSettings.GetValue(wg, null) : null;
            if (!s_rasterInit)
            {
                Type tTc = ovCells[0].GetType();
                s_pTcPoly = tTc.GetProperty("poly", ALL);
                s_pTcNode = tTc.GetProperty("node", ALL);
                if (wgSettings != null)
                {
                    Type tws = wgSettings.GetType();
                    s_mWgsHasSubworld = tws.GetMethod("HasSubworld", ALL, null, new Type[] { typeof(string) }, null);
                    s_mWgsGetSubWorld = tws.GetMethod("GetSubWorld", ALL, null, new Type[] { typeof(string) }, null);
                }
                Type tPoly = s_asmFp.GetType("Delaunay.Geo.Polygon", true);
                s_fPolyVerts = tPoly.GetField("vertices", ALL);
                s_pPolyBounds = tPoly.GetProperty("bounds", ALL);
                Type tRect = s_asmCore.GetType("UnityEngine.Rect", true);
                s_pRectXMax = tRect.GetProperty("xMax", ALL);
                s_pRectYMax = tRect.GetProperty("yMax", ALL);
                Type tVec2 = s_asmCore.GetType("UnityEngine.Vector2", true);
                s_fVec2X = tVec2.GetField("x", ALL);
                s_fVec2Y = tVec2.GetField("y", ALL);
                s_rasterInit = true;
            }

            float maxPolyX = 0f, maxPolyY = 0f;
            for (int i = 0; i < ovCells.Count; i++)
            {
                object poly = s_pTcPoly != null ? s_pTcPoly.GetValue(ovCells[i], null) : null;
                if (poly == null) continue;
                object rect = s_pPolyBounds.GetValue(poly, null);
                float xmax = (float)s_pRectXMax.GetValue(rect, null);
                float ymax = (float)s_pRectYMax.GetValue(rect, null);
                if (xmax > maxPolyX) maxPolyX = xmax;
                if (ymax > maxPolyY) maxPolyY = ymax;
            }
            float offX = (wpX > 0 && maxPolyX > w + 4f) ? (float)wpX : 0f;
            float offY = (wpY > 0 && maxPolyY > h + 4f) ? (float)wpY : 0f;

            float[] vx = new float[64];
            float[] vy = new float[64];
            float[] xs = new float[64];

            for (int c = 0; c < ovCells.Count; c++)
            {
                object ov = ovCells[c];
                byte zone = 255;
                if (wgSettings != null && s_mWgsGetSubWorld != null && s_pTcNode != null)
                {
                    object nodeObj = s_pTcNode.GetValue(ov, null);
                    if (nodeObj != null)
                    {
                        if (s_pNodeType == null) s_pNodeType = nodeObj.GetType().GetProperty("type", ALL);
                        string subName = s_pNodeType != null ? (s_pNodeType.GetValue(nodeObj, null) as string) : null;
                        if (!string.IsNullOrEmpty(subName) &&
                            (s_mWgsHasSubworld == null || (bool)s_mWgsHasSubworld.Invoke(wgSettings, new object[] { subName })))
                        {
                            object subWorld = s_mWgsGetSubWorld.Invoke(wgSettings, new object[] { subName });
                            if (subWorld != null)
                            {
                                if (s_pSubZoneType == null) s_pSubZoneType = subWorld.GetType().GetProperty("zoneType", ALL);
                                if (s_pSubZoneType != null) zone = Convert.ToByte(s_pSubZoneType.GetValue(subWorld, null));
                            }
                        }
                    }
                }
                object poly = s_pTcPoly != null ? s_pTcPoly.GetValue(ov, null) : null;
                if (poly == null) continue;

                IList verts = s_fPolyVerts.GetValue(poly) as IList;
                if (verts == null || verts.Count < 3) continue;

                int vn = verts.Count;
                if (vn > vx.Length)
                {
                    vx = new float[vn];
                    vy = new float[vn];
                    xs = new float[vn];
                }
                float minY = float.MaxValue, maxY = float.MinValue;
                for (int v = 0; v < vn; v++)
                {
                    object pt = verts[v];
                    float px = (float)s_fVec2X.GetValue(pt) - offX;
                    float py = (float)s_fVec2Y.GetValue(pt) - offY;
                    vx[v] = px;
                    vy[v] = py;
                    if (py < minY) minY = py;
                    if (py > maxY) maxY = py;
                }

                int y0 = Math.Max(0, (int)Math.Floor(minY));
                int y1 = Math.Min(h - 1, (int)Math.Ceiling(maxY));

                for (int y = y0; y <= y1; y++)
                {
                    float py = y + 0.5f;
                    int nx = 0;
                    for (int i = 0, j = vn - 1; i < vn; j = i++)
                    {
                        float yi = vy[i], yj = vy[j];
                        if ((yi > py) != (yj > py))
                            xs[nx++] = (vx[j] - vx[i]) * (py - yi) / (yj - yi) + vx[i];
                    }
                    if (nx < 2) continue;
                    for (int a = 1; a < nx; a++)
                    {
                        float key = xs[a];
                        int b = a - 1;
                        while (b >= 0 && xs[b] > key)
                        {
                            xs[b + 1] = xs[b];
                            b--;
                        }
                        xs[b + 1] = key;
                    }
                    int rowOff = y * w;
                    for (int m = 0; m + 1 < nx; m += 2)
                    {
                        int xStart = Math.Max(0, (int)Math.Ceiling(xs[m] - 0.5f));
                        int xEnd = Math.Min(w - 1, (int)Math.Floor(xs[m + 1] - 0.5f));
                        for (int x = xStart; x <= xEnd; x++)
                            grid[rowOff + x] = zone;
                    }
                }
            }
            return grid;
        }

        static CachedGeyserPool GetOrBuildGeyserPool(string activeDlcCsv)
        {
            string key = activeDlcCsv ?? "";
            CachedGeyserPool cached;
            if (s_geyserPoolCache.TryGetValue(key, out cached))
                return cached;

            HashSet<string> activeDlcs = ParseDlcCsv(key);
            List<GeyserPoolEntry> gp;
            Dictionary<string, GeyserPoolEntry> byPrefab;
            Dictionary<string, GeyserPoolEntry> byRaw;
            BuildGeyserPools(activeDlcs, out gp, out byPrefab, out byRaw);

            cached = new CachedGeyserPool
            {
                GenericPool = gp,
                AllByPrefab = byPrefab,
                AllByRaw = byRaw
            };
            s_geyserPoolCache[key] = cached;
            return cached;
        }

        static HashSet<string> ParseDlcCsv(string csv)
        {
            HashSet<string> set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (string.IsNullOrEmpty(csv)) return set;
            set.Add("");
            string[] parts = csv.Split(',');
            for (int i = 0; i < parts.Length; i++)
            {
                string s = parts[i].Trim();
                if (s.Length > 0 && !string.Equals(s, "VANILLA", StringComparison.OrdinalIgnoreCase))
                    set.Add(s);
            }
            return set;
        }

        static void BuildGeyserPools(
            HashSet<string> activeDlcs,
            out List<GeyserPoolEntry> genericPool,
            out Dictionary<string, GeyserPoolEntry> allByPrefab,
            out Dictionary<string, GeyserPoolEntry> allByRaw)
        {
            genericPool = new List<GeyserPoolEntry>();
            allByPrefab = new Dictionary<string, GeyserPoolEntry>(StringComparer.OrdinalIgnoreCase);
            allByRaw = new Dictionary<string, GeyserPoolEntry>(StringComparer.OrdinalIgnoreCase);

            object gcfg = Activator.CreateInstance(s_tGeyserGenericConfig);
            IList configs = s_mGeyserGenConfigs.Invoke(gcfg, null) as IList;
            if (configs == null) return;

            for (int i = 0; i < configs.Count; i++)
            {
                object p = configs[i];
                Type tp = p.GetType();
                bool isGeneric = (bool)tp.GetField("isGenericGeyser", ALL).GetValue(p);
                object gt = tp.GetField("geyserType", ALL).GetValue(p);
                Type tgt = gt.GetType();

                string prefabId = tp.GetField("id", ALL).GetValue(p) as string;
                string rawId = tgt.GetField("id", ALL).GetValue(gt) as string;
                object skObj = tp.GetField("nameStringKey", ALL).GetValue(p);
                string nameKey = skObj != null ? (skObj.GetType().GetField("String", ALL).GetValue(skObj) as string) : null;
                string locName = TryGetString(nameKey);

                GeyserPoolEntry entry = new GeyserPoolEntry
                {
                    PrefabId = prefabId ?? "",
                    RawId = rawId ?? "",
                    LocalizedName = !string.IsNullOrEmpty(locName) ? CleanRichText(locName) : null,
                    GeyserTypeObj = gt
                };
                if (!string.IsNullOrEmpty(entry.PrefabId)) allByPrefab[entry.PrefabId] = entry;
                if (!string.IsNullOrEmpty(entry.RawId)) allByRaw[entry.RawId] = entry;

                if (!isGeneric) continue;

                MethodInfo mReq = tgt.GetMethod("GetRequiredDlcIds", ALL);
                MethodInfo mForb = tgt.GetMethod("GetForbiddenDlcIds", ALL);
                string[] reqDlcs = mReq != null ? (mReq.Invoke(gt, null) as string[]) : null;
                string[] forbDlcs = mForb != null ? (mForb.Invoke(gt, null) as string[]) : null;

                if (activeDlcs != null && activeDlcs.Count > 0)
                {
                    bool ok = true;
                    if (reqDlcs != null && reqDlcs.Length > 0)
                    {
                        for (int k = 0; k < reqDlcs.Length; k++)
                        {
                            if (!string.IsNullOrEmpty(reqDlcs[k]) && !activeDlcs.Contains(reqDlcs[k])) { ok = false; break; }
                        }
                    }
                    if (ok && forbDlcs != null && forbDlcs.Length > 0)
                    {
                        for (int k = 0; k < forbDlcs.Length; k++)
                        {
                            if (!string.IsNullOrEmpty(forbDlcs[k]) && activeDlcs.Contains(forbDlcs[k])) { ok = false; break; }
                        }
                    }
                    if (!ok) continue;
                }

                genericPool.Add(entry);
            }
        }

        static object FindGeyserTypeById(string rawTypeId)
        {
            if (string.IsNullOrEmpty(rawTypeId) || s_fGcTypesList == null || s_fGtId == null) return null;
            try
            {
                IList list = s_fGcTypesList.GetValue(null) as IList;
                if (list == null) return null;
                for (int i = 0; i < list.Count; i++)
                {
                    object gt = list[i];
                    string id = s_fGtId.GetValue(gt) as string;
                    if (string.Equals(id, rawTypeId, StringComparison.OrdinalIgnoreCase))
                        return gt;
                }
            }
            catch { }
            return null;
        }

        static bool TryResolveFixedGeyserPreset(
            string prefabId,
            Dictionary<string, GeyserPoolEntry> allByPrefab,
            Dictionary<string, GeyserPoolEntry> allByRaw,
            out object typeIdHash,
            out object geyserTypeObj,
            out float presetMin,
            out float presetMax)
        {
            typeIdHash = null;
            geyserTypeObj = null;
            presetMin = 0f;
            presetMax = 1f;

            // 1) Read real prefab GeyserConfigurator component if Assets is populated
            if (s_mAssetsGetPrefab != null && s_cTagStr != null && s_tGeyserCfg != null)
            {
                try
                {
                    object tag = s_cTagStr.Invoke(new object[] { prefabId });
                    object go = s_mAssetsGetPrefab.Invoke(null, new object[] { tag });
                    if (go != null)
                    {
                        MethodInfo mGetComp = go.GetType().GetMethod("GetComponent", ALL, null, new Type[] { typeof(Type) }, null);
                        object gc = mGetComp != null ? mGetComp.Invoke(go, new object[] { s_tGeyserCfg }) : null;
                        if (gc != null)
                        {
                            object hs = s_fGcPresetType.GetValue(gc);
                            if (hs != null)
                            {
                                typeIdHash = hs;
                                presetMin = (float)s_fGcPresetMin.GetValue(gc);
                                presetMax = (float)s_fGcPresetMax.GetValue(gc);
                                if (s_mGcFindType != null)
                                {
                                    try { geyserTypeObj = s_mGcFindType.Invoke(null, new object[] { hs }); } catch { }
                                }
                                return true;
                            }
                        }
                    }
                }
                catch { }
            }

            // 2) Fallback: match by prefab id / raw geyserType id (used in headless mode & when Assets isn't populated)
            string guessRaw = null;
            if (prefabId.StartsWith("GeyserGeneric_", StringComparison.Ordinal)) guessRaw = prefabId.Substring("GeyserGeneric_".Length);
            else if (string.Equals(prefabId, "Geyser", StringComparison.Ordinal)) { guessRaw = "steam"; presetMin = 0.5f; presetMax = 0.75f; }
            else if (string.Equals(prefabId, "MethaneGeyser", StringComparison.Ordinal)) { guessRaw = "methane"; presetMin = 0.35f; presetMax = 0.65f; }
            else if (string.Equals(prefabId, "ChlorineGeyser", StringComparison.Ordinal)) { guessRaw = "chlorine_gas"; presetMin = 0.35f; presetMax = 0.65f; }
            else if (string.Equals(prefabId, "SmallReefGeyser", StringComparison.Ordinal)) { guessRaw = "salt_water"; presetMin = 0f; presetMax = 1f; }
            else if (string.Equals(prefabId, "NiobiumGeyser", StringComparison.Ordinal)) { guessRaw = "molten_niobium"; presetMin = 0f; presetMax = 1f; }

            GeyserPoolEntry e;
            if (allByPrefab.TryGetValue(prefabId, out e) && e.GeyserTypeObj != null)
            {
                geyserTypeObj = e.GeyserTypeObj;
                typeIdHash = s_fGtIdHash.GetValue(geyserTypeObj);
                return true;
            }

            if (!string.IsNullOrEmpty(guessRaw))
            {
                if (allByRaw.TryGetValue(guessRaw, out e) && e.GeyserTypeObj != null)
                {
                    geyserTypeObj = e.GeyserTypeObj;
                    typeIdHash = s_fGtIdHash.GetValue(geyserTypeObj);
                    return true;
                }
                geyserTypeObj = FindGeyserTypeById(guessRaw);
                if (geyserTypeObj != null)
                {
                    typeIdHash = s_fGtIdHash.GetValue(geyserTypeObj);
                    return true;
                }
            }

            return false;
        }

        static float RollGeyser(object krand, float min, float max)
        {
            double u = (double)s_mKRandomNextDbl.Invoke(krand, null);
            return min + (float)(u * (double)(max - min));
        }

        static void PopulateGeyserStats(PoiOut poi, object krand, object typeIdHash, object geyserTypeObj, float pMin, float pMax)
        {
            if (s_tGeyserInstCfg == null || s_mKRandomNextDbl == null || typeIdHash == null) return;
            try
            {
                if (krand == null)
                    krand = s_cKRandomInt.Invoke(new object[] { poi.X + poi.Y });

                // Replicate GeyserConfigurator.CreateRandomInstance roll order:
                // 1) rateRoll(min, max)
                // 2) iterationLengthRoll(0, 1)
                // 3) iterationPercentRoll(min, max)
                // 4) yearLengthRoll(0, 1)
                // 5) yearPercentRoll(min, max)
                float rRate = RollGeyser(krand, pMin, pMax);
                float rIterLen = RollGeyser(krand, 0f, 1f);
                float rIterPct = RollGeyser(krand, pMin, pMax);
                float rYearLen = RollGeyser(krand, 0f, 1f);
                float rYearPct = RollGeyser(krand, pMin, pMax);

                object cfg = Activator.CreateInstance(s_tGeyserInstCfg);
                s_fGicTypeId.SetValue(cfg, typeIdHash);
                s_fGicRateRoll.SetValue(cfg, rRate);
                s_fGicIterLenRoll.SetValue(cfg, rIterLen);
                s_fGicIterPctRoll.SetValue(cfg, rIterPct);
                s_fGicYearLenRoll.SetValue(cfg, rYearLen);
                s_fGicYearPctRoll.SetValue(cfg, rYearPct);

                s_mGicInit.Invoke(cfg, new object[] { false });

                float avgKgS = (float)s_mGicGetAvg.Invoke(cfg, null);
                float emitKgS = (float)s_mGicGetEmit.Invoke(cfg, null);
                float tempK = (float)s_mGicGetTemp.Invoke(cfg, null);
                float onSec = (float)s_mGicGetOnDur.Invoke(cfg, null);
                float iterSec = (float)s_mGicGetIterLen.Invoke(cfg, null);
                float yOnSec = (float)s_mGicGetYearOnDur.Invoke(cfg, null);
                float yLenSec = (float)s_mGicGetYearLen.Invoke(cfg, null);

                poi.HasGeyserStats = 1;
                poi.AvgYieldGps = avgKgS * 1000f;
                poi.EruptRateGps = emitKgS * 1000f;
                poi.OutputTempC = tempK - 273.15f;
                poi.EruptSec = onSec;
                poi.IdleSec = Math.Max(0f, iterSec - onSec);
                poi.ActiveCycles = yOnSec / 600f;
                poi.DormantCycles = Math.Max(0f, (yLenSec - yOnSec) / 600f);

                object gt = geyserTypeObj;
                if (gt == null && s_mGicGetType != null)
                {
                    try { gt = s_mGicGetType.Invoke(cfg, null); } catch { }
                }

                float pct = ComputeAnalyticalPercentile(gt, avgKgS, pMin, pMax);
                poi.Percentile = pct;
                if (pct >= 85f) poi.Grade = 1;      // S
                else if (pct >= 65f) poi.Grade = 2; // A
                else if (pct >= 35f) poi.Grade = 3; // B
                else poi.Grade = 4;                 // C
            }
            catch { }
        }

        static float ComputeAnalyticalPercentile(object gt, float avgKgS, float pMin, float pMax)
        {
            if (gt == null || s_fGtMinRate == null) return 50f;
            try
            {
                float minRate = (float)s_fGtMinRate.GetValue(gt);
                float maxRate = (float)s_fGtMaxRate.GetValue(gt);
                float minYp = (float)s_fGtMinYearPct.GetValue(gt);
                float maxYp = (float)s_fGtMaxYearPct.GetValue(gt);

                float loR = minRate + (maxRate - minRate) * pMin;
                float hiR = minRate + (maxRate - minRate) * pMax;
                float loYp = minYp + (maxYp - minYp) * pMin;
                float hiYp = minYp + (maxYp - minYp) * pMax;

                if (Math.Abs(hiR - loR) < 1e-4f && Math.Abs(hiYp - loYp) < 1e-4f)
                    return 50f;

                int below = 0;
                int n = s_quantileSteps.Length;
                for (int i = 0; i < n; i++)
                {
                    float rDiv600 = (loR + (hiR - loR) * s_quantileSteps[i]) / 600f;
                    for (int j = 0; j < n; j++)
                    {
                        float yp = loYp + (hiYp - loYp) * s_quantileSteps[j];
                        if (rDiv600 * yp <= avgKgS + 1e-6f) below++;
                    }
                }
                return (below * 100f) / (n * n);
            }
            catch
            {
                return 50f;
            }
        }

        static List<PoiOut> ExtractPois(
            object wgData, int seed, int wpX, int wpY, int w, int h,
            string activeDlcCsv, out int baseStartX, out int baseStartY)
        {
            baseStartX = w / 2;
            baseStartY = h / 2;

            List<PoiOut> res = new List<PoiOut>();
            if (wgData == null) return res;

            object spawnData = wgData.GetType().GetField("gameSpawnData", ALL).GetValue(wgData);
            if (spawnData == null) return res;

            Type tSd = spawnData.GetType();
            object startPosObj = tSd.GetField("baseStartPos", ALL).GetValue(spawnData);
            if (startPosObj != null)
            {
                baseStartX = (int)s_fV2ix.GetValue(startPosObj);
                baseStartY = (int)s_fV2iy.GetValue(startPosObj);
            }

            CachedGeyserPool pool = GetOrBuildGeyserPool(activeDlcCsv);
            List<GeyserPoolEntry> geyserPool = pool.GenericPool;
            Dictionary<string, GeyserPoolEntry> allByPrefab = pool.AllByPrefab;
            Dictionary<string, GeyserPoolEntry> allByRaw = pool.AllByRaw;

            Dictionary<string, string> geyserNameMap = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < geyserPool.Count; i++)
                if (!string.IsNullOrEmpty(geyserPool[i].LocalizedName))
                    geyserNameMap[geyserPool[i].PrefabId] = geyserPool[i].LocalizedName;
            foreach (KeyValuePair<string, GeyserPoolEntry> kv in allByPrefab)
                if (!string.IsNullOrEmpty(kv.Value.LocalizedName))
                    geyserNameMap[kv.Key] = kv.Value.LocalizedName;

            Type tPrefab = s_asmCs.GetType("TemplateClasses.Prefab", true);
            PropertyInfo pId = tPrefab.GetProperty("id", ALL);
            PropertyInfo pLx = tPrefab.GetProperty("location_x", ALL);
            PropertyInfo pLy = tPrefab.GetProperty("location_y", ALL);

            HashSet<string> dedup = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            bool hasHq = false;

            string[] lists = { "buildings", "otherEntities", "pickupables" };
            for (int li = 0; li < lists.Length; li++)
            {
                IList items = tSd.GetField(lists[li], ALL).GetValue(spawnData) as IList;
                if (items == null) continue;
                for (int i = 0; i < items.Count; i++)
                {
                    object pf = items[i];
                    string id = pId.GetValue(pf, null) as string;
                    if (string.IsNullOrEmpty(id)) continue;
                    int lx = (int)pLx.GetValue(pf, null);
                    int ly = (int)pLy.GetValue(pf, null);

                    byte isRandom = 0;
                    object pickedKrand = null;
                    GeyserPoolEntry pickedPoolEntry = null;
                    if (string.Equals(id, "GeyserGeneric", StringComparison.Ordinal))
                    {
                        if (geyserPool.Count > 0)
                        {
                            int gSeed = unchecked(seed + (wpX + lx) + (wpY + ly));
                            pickedKrand = s_cKRandomInt.Invoke(new object[] { gSeed });
                            int pick = (int)s_mKRandomNext2.Invoke(pickedKrand, new object[] { 0, geyserPool.Count });
                            if (pick >= 0 && pick < geyserPool.Count)
                            {
                                pickedPoolEntry = geyserPool[pick];
                                id = pickedPoolEntry.PrefabId;
                            }
                        }
                        isRandom = 1;
                    }

                    string cat = ClassifyPoi(id);
                    if (cat == null) continue;

                    if (string.Equals(id, "Headquarters", StringComparison.Ordinal))
                    {
                        hasHq = true;
                        baseStartX = lx;
                        baseStartY = ly;
                    }

                    string key = id + "@" + lx + "," + ly;
                    if (!dedup.Add(key)) continue;

                    string disp = ResolvePoiDisplayName(id, geyserNameMap);
                    PoiOut poi = new PoiOut
                    {
                        PrefabId = id,
                        Category = cat,
                        DisplayName = disp,
                        X = lx,
                        Y = ly,
                        IsRandomGeyser = isRandom
                    };

                    if (cat == "water_geyser" || cat == "gas_geyser" || cat == "metal_volcano" || cat == "volcano")
                    {
                        if (isRandom == 1 && pickedPoolEntry != null && pickedPoolEntry.GeyserTypeObj != null)
                        {
                            // For GeyserGeneric, note KRandom already consumed 1 Next() for prefab pick BEFORE CreateRandomInstance!
                            // Wait: in actual game spawning, GeyserGenericConfig creates prefab at (wpX+lx, wpY+ly),
                            // then OnSpawn calls CreateRandomInstance with NEW KRandom(globalWorldSeed + pos.x + pos.y)!
                            int gSeed2 = unchecked(seed + (wpX + lx) + (wpY + ly));
                            object krandStats = s_cKRandomInt.Invoke(new object[] { gSeed2 });
                            object gtHash = s_fGtIdHash.GetValue(pickedPoolEntry.GeyserTypeObj);
                            PopulateGeyserStats(poi, krandStats, gtHash, pickedPoolEntry.GeyserTypeObj, 0f, 1f);
                        }
                        else
                        {
                            object gtHash, gtObj;
                            float pMin, pMax;
                            if (TryResolveFixedGeyserPreset(id, allByPrefab, allByRaw, out gtHash, out gtObj, out pMin, out pMax))
                            {
                                int gSeed2 = unchecked(seed + (wpX + lx) + (wpY + ly));
                                object krandStats = s_cKRandomInt.Invoke(new object[] { gSeed2 });
                                PopulateGeyserStats(poi, krandStats, gtHash, gtObj, pMin, pMax);
                            }
                        }
                    }

                    res.Add(poi);
                }
            }

            if (!hasHq && baseStartX > 0 && baseStartY > 0 && baseStartX < w && baseStartY < h)
            {
                string disp = ResolvePoiDisplayName("Headquarters", geyserNameMap);
                res.Insert(0, new PoiOut
                {
                    PrefabId = "Headquarters",
                    Category = "start",
                    DisplayName = disp,
                    X = baseStartX,
                    Y = baseStartY,
                    IsRandomGeyser = 0
                });
            }

            return res;
        }

        static string ClassifyPoi(string id)
        {
            if (string.Equals(id, "Headquarters", StringComparison.Ordinal))
                return "start";

            if (string.Equals(id, "OilWell", StringComparison.Ordinal))
                return "oil";

            if (id.StartsWith("GeyserGeneric_", StringComparison.Ordinal))
            {
                if (id.IndexOf("molten_", StringComparison.Ordinal) >= 0) return "metal_volcano";
                if (id.IndexOf("volcano", StringComparison.Ordinal) >= 0) return "volcano";
                if (id.IndexOf("methane", StringComparison.Ordinal) >= 0 ||
                    id.IndexOf("hydrogen", StringComparison.Ordinal) >= 0 ||
                    id.IndexOf("chlorine", StringComparison.Ordinal) >= 0 ||
                    id.IndexOf("hot_co2", StringComparison.Ordinal) >= 0 ||
                    id.IndexOf("po2", StringComparison.Ordinal) >= 0 ||
                    id.IndexOf("liquid_co2", StringComparison.Ordinal) >= 0)
                    return "gas_geyser";
                return "water_geyser";
            }

            if (string.Equals(id, "NiobiumGeyser", StringComparison.Ordinal)) return "metal_volcano";
            if (string.Equals(id, "MethaneGeyser", StringComparison.Ordinal) ||
                string.Equals(id, "ChlorineGeyser", StringComparison.Ordinal))
                return "gas_geyser";
            if (string.Equals(id, "SmallReefGeyser", StringComparison.Ordinal) ||
                string.Equals(id, "Geyser", StringComparison.Ordinal))
                return "water_geyser";

            if (string.Equals(id, "MegaBrainTank", StringComparison.Ordinal) ||
                string.Equals(id, "LonelyMinionHouse", StringComparison.Ordinal) ||
                string.Equals(id, "LonelyMailBox", StringComparison.Ordinal) ||
                string.Equals(id, "FossilDig", StringComparison.Ordinal) ||
                string.Equals(id, "MorbRoverMaker", StringComparison.Ordinal) ||
                string.Equals(id, "HijackedHeadquarters", StringComparison.Ordinal) ||
                string.Equals(id, "GravitasCreatureManipulator", StringComparison.Ordinal))
                return "story";

            if (string.Equals(id, "MassiveHeatSink", StringComparison.Ordinal) ||
                string.Equals(id, "GeneShuffler", StringComparison.Ordinal) ||
                string.Equals(id, "WarpPortal", StringComparison.Ordinal) ||
                string.Equals(id, "WarpReceiver", StringComparison.Ordinal) ||
                string.Equals(id, "WarpConduitSender", StringComparison.Ordinal) ||
                string.Equals(id, "WarpConduitReceiver", StringComparison.Ordinal) ||
                string.Equals(id, "CryoTank", StringComparison.Ordinal) ||
                string.Equals(id, "TemporalTearOpener", StringComparison.Ordinal) ||
                string.Equals(id, "TemporalTearAnalyzer", StringComparison.Ordinal) ||
                string.Equals(id, "SapTree", StringComparison.Ordinal) ||
                string.Equals(id, "GeothermalControllerEntity", StringComparison.Ordinal) ||
                string.Equals(id, "GeothermalVentEntity", StringComparison.Ordinal) ||
                string.Equals(id, "HeatCompressor", StringComparison.Ordinal) ||
                string.Equals(id, "POICeresTechUnlock", StringComparison.Ordinal) ||
                string.Equals(id, "POIDlc4TechUnlock", StringComparison.Ordinal) ||
                string.Equals(id, "POIDlc5TechUnlock", StringComparison.Ordinal) ||
                string.Equals(id, "PropSurfaceSatellite1", StringComparison.Ordinal) ||
                string.Equals(id, "PropSurfaceSatellite2", StringComparison.Ordinal) ||
                string.Equals(id, "PropSurfaceSatellite3", StringComparison.Ordinal) ||
                string.Equals(id, "MissileLauncher", StringComparison.Ordinal) ||
                string.Equals(id, "GravitasPedestal", StringComparison.Ordinal))
                return "poi";

            return null;
        }

        static string ResolvePoiDisplayName(string id, Dictionary<string, string> geyserNameMap)
        {
            string loc;
            if (geyserNameMap.TryGetValue(id, out loc) && !string.IsNullOrEmpty(loc))
                return loc;

            if (id.StartsWith("GeyserGeneric_", StringComparison.Ordinal))
            {
                string sub = id.Substring("GeyserGeneric_".Length).ToUpperInvariant();
                loc = TryGetString("STRINGS.CREATURES.SPECIES.GEYSER." + sub + ".NAME");
                if (!string.IsNullOrEmpty(loc)) return CleanRichText(loc);
            }

            string upper = id.ToUpperInvariant();
            string[] candidates =
            {
                "STRINGS.BUILDINGS.PREFABS." + upper + ".NAME",
                "STRINGS.CREATURES.SPECIES." + upper + ".NAME",
                "STRINGS.CREATURES.SPECIES.GEYSER." + upper + ".NAME"
            };
            for (int i = 0; i < candidates.Length; i++)
            {
                loc = TryGetString(candidates[i]);
                if (!string.IsNullOrEmpty(loc)) return CleanRichText(loc);
            }
            return id;
        }

        static bool IsSettingsCachePopulated()
        {
            try
            {
                object worldsObj = s_fScWorlds.GetValue(null);
                object clustersObj = s_fScClusters.GetValue(null);
                if (worldsObj == null || clustersObj == null) return false;
                IDictionary wDict = worldsObj.GetType().GetField("worldCache", ALL).GetValue(worldsObj) as IDictionary;
                IDictionary cDict = clustersObj.GetType().GetField("clusterCache", ALL).GetValue(clustersObj) as IDictionary;
                return wDict != null && wDict.Count > 0 && cDict != null && cDict.Count > 0;
            }
            catch { return false; }
        }

        static string TryGetString(string key)
        {
            if (string.IsNullOrEmpty(key)) return null;
            if (s_headlessPo != null)
            {
                string val;
                if (s_headlessPo.TryGetValue(key, out val) && !string.IsNullOrEmpty(val))
                    return val;
            }
            if (s_mStringsTryGet == null || s_fStringEntryVal == null) return null;
            try
            {
                object[] args = new object[] { key, null };
                bool ok = (bool)s_mStringsTryGet.Invoke(null, args);
                if (ok && args[1] != null) return s_fStringEntryVal.GetValue(args[1]) as string;
            }
            catch { }
            return null;
        }

        static string CleanRichText(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            if (s.IndexOf('<') >= 0) s = Regex.Replace(s, "<[^>]+>", "");
            return s.Trim();
        }

        static void WriteBinaryPreview(
            string outPath,
            string clusterPath,
            int seed,
            int worldIndex,
            string worldName,
            int width,
            int height,
            int wpX,
            int wpY,
            int baseStartX,
            int baseStartY,
            int elapsedMs,
            string traitsSummary,
            IList elementsList,
            ushort[] outElem,
            short[] outTemp,
            byte[] zoneGrid,
            List<PoiOut> pois)
        {
            Type tElem = elementsList[0].GetType();
            FieldInfo fIdx = tElem.GetField("idx", ALL);
            FieldInfo fState = tElem.GetField("state", ALL);
            FieldInfo fName = tElem.GetField("<name>k__BackingField", ALL);
            FieldInfo fSubst = tElem.GetField("substance", ALL);

            int maxIdx = elementsList.Count - 1;
            for (int i = 0; i < elementsList.Count; i++)
            {
                int idx = Convert.ToInt32(fIdx.GetValue(elementsList[i]));
                if (idx > maxIdx && idx < 4096) maxIdx = idx;
            }

            byte[] elemR = new byte[maxIdx + 1];
            byte[] elemG = new byte[maxIdx + 1];
            byte[] elemB = new byte[maxIdx + 1];
            byte[] elemS = new byte[maxIdx + 1];
            string[] elemN = new string[maxIdx + 1];

            FieldInfo fUiCol = null, fCr = null, fCg = null, fCb = null;
            for (int i = 0; i < elementsList.Count; i++)
            {
                object el = elementsList[i];
                int idx = Convert.ToInt32(fIdx.GetValue(el));
                if (idx < 0 || idx > maxIdx) continue;
                int st = Convert.ToInt32(fState.GetValue(el)) & 3;
                string nm = CleanRichText(fName.GetValue(el) as string);
                elemS[idx] = (byte)st;
                elemN[idx] = nm;

                object sub = fSubst.GetValue(el);
                if (sub != null)
                {
                    if (fUiCol == null)
                    {
                        fUiCol = sub.GetType().GetField("uiColour", ALL);
                        if (fUiCol == null) fUiCol = sub.GetType().GetField("colour", ALL);
                    }
                    if (fUiCol != null)
                    {
                        object c32 = fUiCol.GetValue(sub);
                        if (c32 != null)
                        {
                            if (fCr == null)
                            {
                                Type tc32 = c32.GetType();
                                fCr = tc32.GetField("r", ALL);
                                fCg = tc32.GetField("g", ALL);
                                fCb = tc32.GetField("b", ALL);
                            }
                            elemR[idx] = (byte)fCr.GetValue(c32);
                            elemG[idx] = (byte)fCg.GetValue(c32);
                            elemB[idx] = (byte)fCb.GetValue(c32);
                        }
                    }
                }
            }

            string dir = Path.GetDirectoryName(outPath);
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                Directory.CreateDirectory(dir);
            string tmpPath = outPath + ".tmp";

            using (FileStream fs = new FileStream(tmpPath, FileMode.Create, FileAccess.Write, FileShare.None))
            using (BinaryWriter bw = new BinaryWriter(fs, Encoding.UTF8))
            {
                bw.Write((byte)'O'); bw.Write((byte)'N'); bw.Write((byte)'I'); bw.Write((byte)'P');
                bw.Write(2); // version 2
                bw.Write(clusterPath ?? "");
                bw.Write(seed);
                bw.Write(worldIndex);
                bw.Write(worldName ?? "");
                bw.Write(width);
                bw.Write(height);
                bw.Write(wpX);
                bw.Write(wpY);
                bw.Write(baseStartX);
                bw.Write(baseStartY);
                bw.Write(elapsedMs);
                bw.Write(traitsSummary ?? "");

                int paletteCount = maxIdx + 1;
                bw.Write(paletteCount);
                for (int i = 0; i < paletteCount; i++)
                {
                    bw.Write(elemR[i]);
                    bw.Write(elemG[i]);
                    bw.Write(elemB[i]);
                    bw.Write(elemS[i]);
                    bw.Write(elemN[i] ?? "");
                }

                int total = width * height;
                for (int i = 0; i < total; i++) bw.Write(outElem[i]);
                for (int i = 0; i < total; i++) bw.Write(outTemp[i]);
                bw.Write(zoneGrid, 0, total);

                WritePoiList(bw, pois);
            }

            if (File.Exists(outPath)) File.Delete(outPath);
            File.Move(tmpPath, outPath);
        }

        static void WritePoiOnlyPreview(
            string outPath,
            string clusterPath,
            int seed,
            int worldIndex,
            string worldName,
            int width,
            int height,
            int wpX,
            int wpY,
            int baseStartX,
            int baseStartY,
            int elapsedMs,
            string traitsSummary,
            List<PoiOut> pois)
        {
            string dir = Path.GetDirectoryName(outPath);
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                Directory.CreateDirectory(dir);
            string tmpPath = outPath + ".tmp";

            using (FileStream fs = new FileStream(tmpPath, FileMode.Create, FileAccess.Write, FileShare.None))
            using (BinaryWriter bw = new BinaryWriter(fs, Encoding.UTF8))
            {
                bw.Write((byte)'O'); bw.Write((byte)'N'); bw.Write((byte)'I'); bw.Write((byte)'P');
                bw.Write(3); // version 3: POIs-only fast screening
                bw.Write(clusterPath ?? "");
                bw.Write(seed);
                bw.Write(worldIndex);
                bw.Write(worldName ?? "");
                bw.Write(width);
                bw.Write(height);
                bw.Write(wpX);
                bw.Write(wpY);
                bw.Write(baseStartX);
                bw.Write(baseStartY);
                bw.Write(elapsedMs);
                bw.Write(traitsSummary ?? "");
                WritePoiList(bw, pois);
            }

            if (File.Exists(outPath)) File.Delete(outPath);
            File.Move(tmpPath, outPath);
        }

        static void WritePoiList(BinaryWriter bw, List<PoiOut> pois)
        {
            bw.Write(pois.Count);
            for (int i = 0; i < pois.Count; i++)
            {
                PoiOut p = pois[i];
                bw.Write(p.PrefabId ?? "");
                bw.Write(p.Category ?? "");
                bw.Write(p.DisplayName ?? "");
                bw.Write(p.X);
                bw.Write(p.Y);
                bw.Write(p.IsRandomGeyser);
                bw.Write(p.HasGeyserStats);
                bw.Write(p.AvgYieldGps);
                bw.Write(p.EruptRateGps);
                bw.Write(p.OutputTempC);
                bw.Write(p.EruptSec);
                bw.Write(p.IdleSec);
                bw.Write(p.ActiveCycles);
                bw.Write(p.DormantCycles);
                bw.Write(p.Grade);
                bw.Write(p.Percentile);
            }
        }

        // ==================== In-Save Commands & Tick (Main Thread ONLY) ====================

        static bool InitInSaveReflection()
        {
            if (s_inSaveResolved) return true;
            string dummy;
            if (!InitAssemblies(out dummy)) return false;
            try
            {
                s_tComponents = s_asmCs.GetType("Components", true);
                s_fCompLiveMinions = s_tComponents.GetField("LiveMinionIdentities", ALL);
                s_fCompGeysers = s_tComponents.GetField("Geysers", ALL);
                s_fCompPickupables = s_tComponents.GetField("Pickupables", ALL);
                s_fCompEquipment = s_tComponents.GetField("Equipment", ALL);
                s_fCompBrains = s_tComponents.GetField("Brains", ALL);
                s_fCompRobots = s_tComponents.GetField("LiveRobotsIdentities", ALL);
                s_fCompAssignableItems = s_tComponents.GetField("AssignableItems", ALL);

                s_tStudyable = s_asmCs.GetType("Studyable", false);
                if (s_tStudyable != null)
                {
                    s_fStudyStudied = s_tStudyable.GetField("studied", ALL);
                    s_fStudyMarked = s_tStudyable.GetField("markedForStudy", ALL);
                    s_mStudyCancel = s_tStudyable.GetMethod("CancelChore", ALL, null, Type.EmptyTypes, null);
                    s_mStudyRefresh = s_tStudyable.GetMethod("Refresh", ALL, null, Type.EmptyTypes, null);
                    s_mStudyTrigger = s_tStudyable.GetMethod("Trigger", ALL, null, new Type[] { typeof(int), typeof(object) }, null);
                }

                Type tGeyser = s_asmCs.GetType("Geyser", false);
                if (tGeyser != null) s_fGeyserStudyable = tGeyser.GetField("studyable", ALL);

                // Resolve shared geyser/preview reflection too so GEYSERLIST/SET/TYPE work without running PREVIEW first
                string rDummy;
                InitReflection(out rDummy);

                s_tGeyser = tGeyser;
                if (s_tGeyser != null)
                {
                    s_fGeyserConfig = s_tGeyser.GetField("configuration", ALL);
                    s_mGeyserUpdateMod = s_tGeyser.GetMethod("UpdateModifier", ALL, null, Type.EmptyTypes, null);
                    s_mGeyserRefreshMeter = s_tGeyser.GetMethod("RefreshStudiedMeter", ALL, null, Type.EmptyTypes, null);
                    s_mGeyserGenName = s_tGeyser.GetMethod("GenerateName", ALL, null, Type.EmptyTypes, null);
                    s_mGeyserLifeTime = s_tGeyser.GetMethod("GetCurrentLifeTime", ALL, null, Type.EmptyTypes, null);
                    s_mGeyserLifeTimeD = s_tGeyser.GetMethod("GetCurrentLifeTimeAsDouble", ALL, null, Type.EmptyTypes, null);
                    s_geyserMemoizerFields = new List<FieldInfo>();
                    FieldInfo[] gfs = s_tGeyser.GetFields(ALL | BindingFlags.DeclaredOnly);
                    for (int i = 0; i < gfs.Length; i++)
                    {
                        if (gfs[i].Name.EndsWith("Memoizer", StringComparison.Ordinal))
                            s_geyserMemoizerFields.Add(gfs[i]);
                    }
                }
                s_tKPrefabId = s_asmCs.GetType("KPrefabID", false) ?? s_asmFp.GetType("KPrefabID", false);
                if (s_tKPrefabId != null) s_fPrefabTag = s_tKPrefabId.GetField("PrefabTag", ALL);
                if (s_tTag != null) s_pTagName = s_tTag.GetProperty("Name", ALL);
                s_tPickupable = s_asmCs.GetType("Pickupable", false);
                if (s_tPickupable != null)
                {
                    s_pPickupStorage = s_tPickupable.GetProperty("storage", ALL);
                    s_pPickupWasAbsorbed = s_tPickupable.GetProperty("wasAbsorbed", ALL);
                    s_pPickupPrimaryElem = s_tPickupable.GetProperty("PrimaryElement", ALL);
                    s_pPickupCachedCell = s_tPickupable.GetProperty("cachedCell", ALL);
                    s_pPickupPreventAbsorb = s_tPickupable.GetProperty("prevent_absorb_until_stored", ALL);
                    s_fPickupAbsorbable = s_tPickupable.GetField("absorbable", ALL);
                    s_mPickupTryAbsorb = s_tPickupable.GetMethod("TryAbsorb", ALL, null, new Type[] { s_tPickupable, typeof(bool), typeof(bool) }, null);
                }
                s_tPrimaryElem = s_asmCs.GetType("PrimaryElement", false);
                if (s_tPrimaryElem != null)
                {
                    s_fPeElementId = s_tPrimaryElem.GetField("ElementID", ALL);
                    s_pPeElement = s_tPrimaryElem.GetProperty("Element", ALL);
                    s_pPeMass = s_tPrimaryElem.GetProperty("Mass", ALL);
                    s_pPeDiseaseIdx = s_tPrimaryElem.GetProperty("DiseaseIdx", ALL);
                }
                s_tEquipment = s_asmCs.GetType("Equipment", false);
                s_tKSelectable = s_asmCs.GetType("KSelectable", false);
                if (s_tKSelectable != null) s_mKSelectGetName = s_tKSelectable.GetMethod("GetName", ALL, null, Type.EmptyTypes, null);
                s_tClusterMgr = s_asmCs.GetType("ClusterManager", false);
                if (s_tClusterMgr != null)
                {
                    s_fClusterMgrInst = s_tClusterMgr.GetField("Instance", ALL);
                    s_mClusterGetWorld = s_tClusterMgr.GetMethod("GetWorld", ALL, null, new Type[] { typeof(int) }, null);
                    s_mClusterSetActiveWorld = s_tClusterMgr.GetMethod("SetActiveWorld", ALL, null, new Type[] { typeof(int) }, null);
                    s_pClusterWorldContainers = s_tClusterMgr.GetProperty("WorldContainers", ALL);
                    s_pClusterActiveWorldId = s_tClusterMgr.GetProperty("activeWorldId", ALL);
                }
                s_tClusterGridEntity = s_asmCs.GetType("ClusterGridEntity", false);
                if (s_tClusterGridEntity != null)
                {
                    s_pCgeName = s_tClusterGridEntity.GetProperty("Name", ALL);
                }
                Type tWc = s_asmCs.GetType("WorldContainer", false);
                if (tWc != null)
                {
                    s_fWorldId = tWc.GetField("id", ALL);
                    s_fWorldName = tWc.GetField("worldName", ALL);
                    s_fWorldOverrideName = tWc.GetField("overrideName", ALL);
                    s_pWorldIsModuleInterior = tWc.GetProperty("IsModuleInterior", ALL);
                    s_mWorldGetOffset = tWc.GetMethod("get_WorldOffset", ALL, null, Type.EmptyTypes, null);
                }
                s_tCamCtrl = s_asmCs.GetType("CameraController", false);
                if (s_tCamCtrl != null)
                {
                    s_fCamCtrlInst = s_tCamCtrl.GetField("<Instance>k__BackingField", ALL);
                    s_fCamBaseCamera = s_tCamCtrl.GetField("baseCamera", ALL);
                    s_pCamTargetPos = s_tCamCtrl.GetProperty("targetPos", ALL);
                    s_pCamOrthoSize = s_tCamCtrl.GetProperty("targetOrthographicSize", ALL);
                    if (s_fCamBaseCamera != null && s_fCamBaseCamera.FieldType != null)
                    {
                        s_pCamAspect = s_fCamBaseCamera.FieldType.GetProperty("aspect", ALL);
                    }
                }
                s_tVec3 = s_asmCore.GetType("UnityEngine.Vector3", true);
                if (s_tVec3 != null)
                {
                    s_fVec3X = s_tVec3.GetField("x", ALL);
                    s_fVec3Y = s_tVec3.GetField("y", ALL);
                    s_fVec3Z = s_tVec3.GetField("z", ALL);
                }
                Type tUtil = s_asmFp.GetType("Util", false);
                Type tCompHero = s_asmCore.GetType("UnityEngine.Component", false);
                if (tCompHero != null)
                    s_pCompGameObject = tCompHero.GetProperty("gameObject", ALL);
                Type tGo = s_asmCore.GetType("UnityEngine.GameObject", false);
                Type tTr = s_asmCore.GetType("UnityEngine.Transform", false);
                Type tCompBase = s_asmCore.GetType("UnityEngine.Component", false);
                s_tGameObject = tGo;
                s_tComponent = tCompBase;
                Type tMono = s_asmFp.GetType("KMonoBehaviour", false);
                if (tMono != null)
                {
                    s_mKMonoTrigger = tMono.GetMethod("Trigger", ALL, null, new Type[] { typeof(int), typeof(object) }, null);
                }
                Type tClusterUtil = s_asmCs.GetType("ClusterUtil", false);
                if (tClusterUtil != null && tMono != null)
                {
                    s_mGetMyWorldId = tClusterUtil.GetMethod("GetMyWorldId", ALL, null, new Type[] { tMono }, null);
                }
                if (tGo != null)
                {
                    s_mGoGetComp = tGo.GetMethod("GetComponent", ALL, null, new Type[] { typeof(Type) }, null);
                    s_mGoSetActive = tGo.GetMethod("SetActive", ALL, null, new Type[] { typeof(bool) }, null);
                    s_pGoTransform = tGo.GetProperty("transform", ALL);
                    s_pGoActiveInHierarchy = tGo.GetProperty("activeInHierarchy", ALL);
                }
                if (tCompBase != null) s_pCompTransform = tCompBase.GetProperty("transform", ALL);
                if (tTr != null) s_mTrGetPos = tTr.GetMethod("get_position", ALL, null, Type.EmptyTypes, null);
                s_cVec3F3 = s_tVec3 != null ? s_tVec3.GetConstructor(ALL, null, new Type[] { typeof(float), typeof(float), typeof(float) }, null) : null;
                if (s_tCamCtrl != null && s_tVec3 != null)
                {
                    s_mCamSetTargetPos = s_tCamCtrl.GetMethod("SetTargetPos", ALL, null,
                        new Type[] { s_tVec3, typeof(float), typeof(bool) }, null);
                }
                if (tUtil != null && tGo != null && s_tVec3 != null)
                {
                    s_mUtilKInst2 = tUtil.GetMethod("KInstantiate", ALL, null, new Type[] { tGo, s_tVec3 }, null);
                    s_mUtilKDest1 = tUtil.GetMethod("KDestroyGameObject", ALL, null, new Type[] { tGo }, null);
                }

                s_tModifiers = s_asmCs.GetType("Klei.AI.Modifiers", false);
                if (s_tModifiers != null)
                {
                    s_fModAmounts = s_tModifiers.GetField("amounts", ALL);
                    s_fModAttrs = s_tModifiers.GetField("attributes", ALL);
                }

                s_tAmounts = s_asmCs.GetType("Klei.AI.Amounts", false);
                Type tAmtInst = s_asmCs.GetType("Klei.AI.AmountInstance", false);
                if (s_tAmounts != null && tAmtInst != null)
                {
                    s_mAmountsGet = s_tAmounts.GetMethod("Get", ALL, null, new Type[] { typeof(string) }, null);
                    s_mAmtGetMax = tAmtInst.GetMethod("GetMax", ALL);
                    s_mAmtSetVal = tAmtInst.GetMethod("SetValue", ALL, null, new Type[] { typeof(float) }, null);
                    s_fAmtInstValue = tAmtInst.GetField("value", ALL);
                }

                Type tAttrs = s_asmCs.GetType("Klei.AI.Attributes", false);
                Type tAttrInst = s_asmCs.GetType("Klei.AI.AttributeInstance", false);
                s_tAttrMod = s_asmCs.GetType("Klei.AI.AttributeModifier", false);
                if (tAttrs != null && tAttrInst != null && s_tAttrMod != null)
                {
                    s_mAttrsGet = tAttrs.GetMethod("Get", ALL, null, new Type[] { typeof(string) }, null);
                    s_fAttrInstMods = tAttrInst.GetField("Modifiers", ALL);
                    s_mAttrInstAdd = tAttrInst.GetMethod("Add", ALL, null, new Type[] { s_tAttrMod }, null);
                    s_mAttrInstRemove = tAttrInst.GetMethod("Remove", ALL, null, new Type[] { s_tAttrMod }, null);
                    s_fAttrModDesc = s_tAttrMod.GetField("Description", ALL);
                    s_cAttrMod6 = s_tAttrMod.GetConstructor(ALL, null, new Type[] { typeof(string), typeof(float), typeof(string), typeof(bool), typeof(bool), typeof(bool) }, null);
                }

                s_tAttrLevels = s_asmCs.GetType("Klei.AI.AttributeLevels", false);
                Type tAttrLvl = s_asmCs.GetType("Klei.AI.AttributeLevel", false);
                if (s_tAttrLevels != null && tAttrLvl != null)
                {
                    s_mAttrLevelGet = s_tAttrLevels.GetMethod("GetAttributeLevel", ALL, null, new Type[] { typeof(string) }, null);
                    s_mAttrLevelSet = s_tAttrLevels.GetMethod("SetLevel", ALL, null, new Type[] { typeof(string), typeof(int) }, null);
                    s_fAttrLevelVal = tAttrLvl.GetField("level", ALL);
                }

                s_tTraits = s_asmCs.GetType("Klei.AI.Traits", false);
                Type tTrait = s_asmCs.GetType("Klei.AI.Trait", false);
                if (s_tTraits != null && tTrait != null)
                {
                    s_fTraitList = s_tTraits.GetField("TraitList", ALL);
                    s_fTraitsIds = s_tTraits.GetField("TraitIds", ALL);
                    s_mTraitsRemove = s_tTraits.GetMethod("Remove", ALL, null, new Type[] { tTrait }, null);
                    s_mTraitsAdd = s_tTraits.GetMethod("Add", ALL, null, new Type[] { tTrait }, null);
                    s_mTraitsHasStr = s_tTraits.GetMethod("HasTrait", ALL, null, new Type[] { typeof(string) }, null);
                    s_mTraitGetName = tTrait.GetMethod("GetName", ALL);
                    s_mTraitGetTooltip = tTrait.GetMethod("GetTooltip", ALL, null, Type.EmptyTypes, null);
                    s_fTraitPositive = tTrait.GetField("PositiveTrait", ALL);
                    s_fTraitOnAdd = tTrait.GetField("OnAddTrait", ALL);
                    s_fTraitDisabledChores = tTrait.GetField("disabledChoreGroups", ALL);
                    s_fTraitShouldSave = tTrait.GetField("ShouldSave", ALL);
                    for (Type bt = tTrait; bt != null && s_fTraitDesc == null; bt = bt.BaseType)
                        s_fTraitDesc = bt.GetField("description", ALL | BindingFlags.DeclaredOnly);
                }

                s_tDb = s_asmCs.GetType("Db", false);
                if (s_tDb != null)
                {
                    s_mDbGet = s_tDb.GetMethod("Get", ALL, null, Type.EmptyTypes, null);
                    s_fDbTraits = s_tDb.GetField("traits", ALL);
                }
                s_tDupStats = s_asmCs.GetType("TUNING.DUPLICANTSTATS", false);

                Type tComp = s_asmCore.GetType("UnityEngine.Component", true);
                s_tComponent = tComp;
                s_mGetComponent = tComp.GetMethod("GetComponent", ALL, null, new Type[] { typeof(Type) }, null);
                s_tUnityObj = s_asmCore.GetType("UnityEngine.Object", true);
                s_mUnityFindObjects = s_tUnityObj.GetMethod("FindObjectsOfType", ALL, null, new Type[] { typeof(Type) }, null);
                s_mUnityDestroy1 = s_tUnityObj.GetMethod("Destroy", ALL, null, new Type[] { s_tUnityObj }, null);

                s_tVec3 = s_asmCore.GetType("UnityEngine.Vector3", true);

                s_tGrid = s_asmCs.GetType("Grid", true);
                s_fGridW = s_tGrid.GetField("WidthInCells", ALL);
                s_fGridC = s_tGrid.GetField("CellCount", ALL);
                s_fGridElemIdx = s_tGrid.GetField("ElementIdx", ALL);
                s_fGridMass = s_tGrid.GetField("Mass", ALL);
                s_fGridTemp = s_tGrid.GetField("Temperature", ALL);
                s_fGridDisIdx = s_tGrid.GetField("DiseaseIdx", ALL);
                s_fGridDisCnt = s_tGrid.GetField("DiseaseCount", ALL);
                s_fGridWorldIdx = s_tGrid.GetField("WorldIdx", ALL);
                s_fGridObjects = s_tGrid.GetField("Objects", ALL);
                if (s_fGridObjects != null)
                    s_mObjectLayerGetItem = s_fGridObjects.FieldType.GetMethod("get_Item", ALL);
                s_tObjectLayer = s_asmCs.GetType("ObjectLayer", false);
                if (s_tObjectLayer != null)
                {
                    s_layerBuilding = Enum.Parse(s_tObjectLayer, "Building");
                    s_layerFoundation = Enum.Parse(s_tObjectLayer, "FoundationTile");
                    s_layerMinion = Enum.Parse(s_tObjectLayer, "Minion");
                    s_layerCritter = Enum.Parse(s_tObjectLayer, "Critter");
                    s_layerPlant = Enum.Parse(s_tObjectLayer, "Plants");
                }
                Type[] oneInt = new Type[] { typeof(int) };
                if (s_fGridElemIdx != null) s_mGridGetElemIdx = s_fGridElemIdx.FieldType.GetMethod("get_Item", ALL, null, oneInt, null);
                if (s_fGridMass != null) s_mGridGetMass = s_fGridMass.FieldType.GetMethod("get_Item", ALL, null, oneInt, null);
                if (s_fGridTemp != null) s_mGridGetTemp = s_fGridTemp.FieldType.GetMethod("get_Item", ALL, null, oneInt, null);
                if (s_fGridDisIdx != null) s_mGridGetDisIdx = s_fGridDisIdx.FieldType.GetMethod("get_Item", ALL, null, oneInt, null);
                if (s_fGridDisCnt != null) s_mGridGetDisCnt = s_fGridDisCnt.FieldType.GetMethod("get_Item", ALL, null, oneInt, null);
                s_mGridIsValidCell = s_tGrid.GetMethod("IsValidCell", ALL, null, oneInt, null);
                s_mGridPosToCell = s_tGrid.GetMethod("PosToCell", ALL, null, new Type[] { s_tVec3 }, null);

                Type tApp = s_asmCore.GetType("UnityEngine.Application", false);
                if (tApp != null) s_pAppIsFocused = tApp.GetProperty("isFocused", ALL);
                s_tSelectTool = s_asmCs.GetType("SelectTool", false);
                if (s_tSelectTool != null)
                {
                    s_fSelectToolInst = s_tSelectTool.GetField("Instance", ALL);
                    s_fSelectSelected = s_tSelectTool.GetField("selected", ALL);
                    s_fSelectCell = s_tSelectTool.GetField("selectedCell", ALL);
                    s_mSelectGetSelectedCell = s_tSelectTool.GetMethod("GetSelectedCell", ALL, null, Type.EmptyTypes, null);
                }
                if (s_asmFp != null)
                {
                    Type tKim = s_asmFp.GetType("KInputManager", false);
                    if (tKim != null)
                        s_fKInputDevToolFocus = tKim.GetField("devToolFocus", ALL);
                }
                s_tCellSelObj = s_asmCs.GetType("CellSelectionObject", false);
                if (s_tCellSelObj != null)
                {
                    s_fCsoSelectedCell = s_tCellSelObj.GetField("selectedCell", ALL);
                    s_fCsoMouseCell = s_tCellSelObj.GetField("mouseCell", ALL);
                }

                s_tElementLoader = s_asmCs.GetType("ElementLoader", true);
                s_fElements = s_tElementLoader.GetField("elements", ALL);

                s_tPlayerCtrl = s_asmCs.GetType("PlayerController", false);
                if (s_tPlayerCtrl != null)
                {
                    s_fPcInst = s_tPlayerCtrl.GetField("<Instance>k__BackingField", ALL);
                    s_mPcGetCursor = s_tPlayerCtrl.GetMethod("GetCursorPos", ALL, null, Type.EmptyTypes, null);
                }

                s_tPopFX = s_asmCs.GetType("PopFXManager", false);
                if (s_tPopFX != null)
                {
                    s_fPopInst = s_tPopFX.GetField("Instance", ALL);
                    s_fPopReady = s_tPopFX.GetField("ready", ALL);
                    s_fPopSpritePlus = s_tPopFX.GetField("sprite_Plus", ALL);
                    Type tSprite = s_asmCore.GetType("UnityEngine.Sprite", false);
                    Type tTransform = s_asmCore.GetType("UnityEngine.Transform", false);
                    if (tSprite != null && tTransform != null)
                    {
                        s_mPopSpawnFx = s_tPopFX.GetMethod("SpawnFX", ALL, null,
                            new Type[] { tSprite, typeof(string), tTransform, s_tVec3, typeof(float), typeof(bool), typeof(bool) }, null);
                    }
                }

                s_tSimMessages = s_asmCs.GetType("SimMessages", false);
                s_tSimHashes = s_asmCs.GetType("SimHashes", false);
                if (s_tSimMessages != null)
                {
                    MethodInfo[] ms = s_tSimMessages.GetMethods(ALL);
                    for (int i = 0; i < ms.Length; i++)
                    {
                        if (ms[i].Name == "ReplaceElement" && ms[i].GetParameters().Length == 8)
                        {
                            s_mSimReplaceElem = ms[i];
                            break;
                        }
                    }
                }
                if (s_tSimHashes != null)
                {
                    try { s_simVacuumEnum = Enum.Parse(s_tSimHashes, "Vacuum", true); } catch { }
                }

                s_tSaveLoader = s_asmCs.GetType("SaveLoader", false);
                if (s_tSaveLoader != null)
                {
                    s_pSaveLoaderInst = s_tSaveLoader.GetProperty("Instance", ALL);
                    s_mSaveGetPath = s_tSaveLoader.GetMethod("GetActiveSaveFilePath", ALL, null, Type.EmptyTypes, null);
                }

                s_tImmigration = s_asmCs.GetType("Immigration", false);
                if (s_tImmigration != null)
                {
                    s_fImmigrationInst = s_tImmigration.GetField("Instance", ALL)
                        ?? s_tImmigration.GetField("<Instance>k__BackingField", ALL);
                    s_pImmigrationInst = s_tImmigration.GetProperty("Instance", ALL);
                    s_fTimeBeforeSpawn = s_tImmigration.GetField("timeBeforeSpawn", ALL);
                    s_pTimeBeforeSpawn = s_tImmigration.GetProperty("timeBeforeSpawn", ALL);
                }

                s_tGame = s_asmCs.GetType("Game", false);
                if (s_tGame != null)
                {
                    s_pGameInstance = s_tGame.GetProperty("Instance", ALL);
                    s_fGameInstance = s_tGame.GetField("<Instance>k__BackingField", ALL) ?? s_tGame.GetField("Instance", ALL);
                    s_fGasConduitFlow = s_tGame.GetField("gasConduitFlow", ALL);
                    s_fLiquidConduitFlow = s_tGame.GetField("liquidConduitFlow", ALL);
                    s_fGasConduitSys = s_tGame.GetField("gasConduitSystem", ALL);
                    s_fLiquidConduitSys = s_tGame.GetField("liquidConduitSystem", ALL);
                    if (s_fLiquidConduitSys != null)
                        s_mSysGetConnections = s_fLiquidConduitSys.FieldType.GetMethod("GetConnections", ALL, null, new Type[] { typeof(int), typeof(bool) }, null);
                    s_fGameDebugWasUsed = s_tGame.GetField("debugWasUsed", ALL);
                }
                s_tSaveGame = s_asmCs.GetType("SaveGame", false);
                if (s_tSaveGame != null)
                {
                    s_fSaveSandboxEnabled = s_tSaveGame.GetField("sandboxEnabled", ALL);
                    s_fSaveGameInstance = s_tSaveGame.GetField("Instance", ALL);
                }
                s_tConduitFlow = s_asmCs.GetType("ConduitFlow", false);
                s_tConduitContents = s_tConduitFlow != null
                    ? (s_tConduitFlow.GetNestedType("ConduitContents", ALL) ?? s_asmCs.GetType("ConduitContents", false))
                    : s_asmCs.GetType("ConduitContents", false);
                if (s_tConduitFlow != null)
                {
                    s_fConduitSoaInfo = s_tConduitFlow.GetField("soaInfo", ALL);
                    s_mFlowGetContents = s_tConduitFlow.GetMethod("GetContents", ALL);
                    s_mFlowSetContents = s_tConduitFlow.GetMethod("SetContents", ALL);
                    s_mFlowHasConduit = s_tConduitFlow.GetMethod("HasConduit", ALL, null, new Type[] { typeof(int) }, null);
                }
                if (s_fConduitSoaInfo != null)
                {
                    Type soaType = s_fConduitSoaInfo.FieldType;
                    s_mSoaGetConduit = soaType.GetMethod("GetConduit", ALL, null, new Type[] { typeof(int) }, null);
                    s_pSoaNumEntries = soaType.GetProperty("NumEntries", ALL);
                    s_fSoaCells = soaType.GetField("cells", ALL);
                }
                if (s_tConduitContents != null)
                {
                    s_fConduitContentsEmpty = s_tConduitContents.GetField("Empty", ALL);
                    s_fConduitContentsElement = s_tConduitContents.GetField("element", ALL);
                    s_pConduitContentsMass = s_tConduitContents.GetProperty("mass", ALL);
                }

                // M1-③：移民候选重抽与打印舱方案（全量 null-safe，缺失时自动降级只读）
                if (s_tHashedString == null) s_tHashedString = s_asmFp.GetType("HashedString", false);
                if (s_tHashedString != null)
                {
                    s_fHsHash = s_tHashedString.GetField("hash", ALL);
                    s_cHashedStringStr = s_tHashedString.GetConstructor(ALL, null, new Type[] { typeof(string) }, null);
                }
                if (s_tTag == null) s_tTag = s_asmFp.GetType("Tag", false);
                if (s_tTag != null)
                {
                    if (s_cTagStr == null) s_cTagStr = s_tTag.GetConstructor(ALL, null, new Type[] { typeof(string) }, null);
                    if (s_pTagName == null) s_pTagName = s_tTag.GetProperty("Name", ALL);
                }
                if (s_tAssets == null) s_tAssets = s_asmCs.GetType("Assets", false);
                if (s_tAssets != null && s_tTag != null && s_mAssetsGetPrefab == null)
                    s_mAssetsGetPrefab = s_tAssets.GetMethod("GetPrefab", ALL, null, new Type[] { s_tTag }, null);

                s_tImmigrantScreen = s_asmCs.GetType("ImmigrantScreen", false);
                if (s_tImmigrantScreen != null)
                    s_fImmigrantScreenInst = s_tImmigrantScreen.GetField("instance", ALL);
                try { s_tMinionSelectScreen = s_asmCs.GetType("MinionSelectScreen", false); } catch { }

                s_tCharSelCtrl = s_asmCs.GetType("CharacterSelectionController", false);
                if (s_tCharSelCtrl != null)
                {
                    s_fCscContainers = FindFieldChain(s_tCharSelCtrl, "containers");
                    s_pCscIsStarter = s_tCharSelCtrl.GetProperty("IsStarterMinion", ALL);
                }
                if (s_fCscContainers == null && s_tImmigrantScreen != null)
                    s_fCscContainers = FindFieldChain(s_tImmigrantScreen, "containers");

                s_tKScreen = s_asmFp.GetType("KScreen", false);
                if (s_tKScreen != null)
                    s_mKScreenIsActive = s_tKScreen.GetMethod("IsActive", ALL, null, Type.EmptyTypes, null);

                s_tCharContainer = s_asmCs.GetType("CharacterContainer", false);
                s_tMinionStartingStats = s_asmCs.GetType("MinionStartingStats", false);
                if (s_tCharContainer != null)
                {
                    s_fCharStats = s_tCharContainer.GetField("stats", ALL);
                    if (s_tMinionStartingStats != null)
                        s_mCharSetMinion = s_tCharContainer.GetMethod("SetMinion", ALL, null, new Type[] { s_tMinionStartingStats }, null);
                }
                if (s_tMinionStartingStats != null)
                {
                    s_fMssName = s_tMinionStartingStats.GetField("Name", ALL);
                    s_fMssPersonality = s_tMinionStartingStats.GetField("personality", ALL);
                    s_fMssTraits = s_tMinionStartingStats.GetField("Traits", ALL);
                    s_fMssStressTrait = s_tMinionStartingStats.GetField("stressTrait", ALL);
                    s_fMssJoyTrait = s_tMinionStartingStats.GetField("joyTrait", ALL);
                    s_fMssStartingLevels = s_tMinionStartingStats.GetField("StartingLevels", ALL);
                    s_fMssSkillAptitudes = s_tMinionStartingStats.GetField("skillAptitudes", ALL);
                    s_fMssIsValid = s_tMinionStartingStats.GetField("IsValid", ALL);
                    if (s_tTag != null)
                        s_cMinionStats5 = s_tMinionStartingStats.GetConstructor(ALL, null,
                            new Type[] { s_tTag, typeof(bool), typeof(string), typeof(string), typeof(bool) }, null);
                }

                Type tPers = s_asmCs.GetType("Personality", false);
                if (tPers != null) s_fPersonalityModel = tPers.GetField("model", ALL);

                s_tCareContainer = s_asmCs.GetType("CarePackageContainer", false);
                if (s_tCareContainer != null)
                {
                    s_fCareInfo = s_tCareContainer.GetField("info", ALL);
                    s_mCareReshuffle = s_tCareContainer.GetMethod("Reshuffle", ALL, null, new Type[] { typeof(bool) }, null);
                }
                s_tCarePkgInfo = s_asmCs.GetType("CarePackageInfo", false);
                if (s_tCarePkgInfo != null)
                {
                    s_fCareInfoId = s_tCarePkgInfo.GetField("id", ALL);
                    s_fCareInfoQty = s_tCarePkgInfo.GetField("quantity", ALL);
                }

                s_tMinionConfig = s_asmCs.GetType("MinionConfig", false);
                if (s_tMinionConfig != null) s_fMinionCfgModel = s_tMinionConfig.GetField("MODEL", ALL);
                s_tBionicMinionConfig = s_asmCs.GetType("BionicMinionConfig", false);
                if (s_tBionicMinionConfig != null)
                {
                    s_fBionicCfgModel = s_tBionicMinionConfig.GetField("MODEL", ALL);
                    s_fBionicDefTraits = s_tBionicMinionConfig.GetField("DEFAULT_BIONIC_TRAITS", ALL);
                }

                if (s_tDb != null) s_fDbSkillGroups = s_tDb.GetField("SkillGroups", ALL);
                Type tSg = s_asmCs.GetType("Database.SkillGroup", false);
                if (tSg != null)
                {
                    s_fSgId = FindFieldChain(tSg, "Id");
                    s_fSgName = FindFieldChain(tSg, "Name");
                    s_fSgIdHash = FindFieldChain(tSg, "IdHash");
                    s_fSgAllowApt = tSg.GetField("allowAsAptitude", ALL);
                    s_fSgRelevantAttrs = tSg.GetField("relevantAttributes", ALL);
                }

                s_tMinionResume = s_asmCs.GetType("MinionResume", false);
                if (s_tMinionResume != null)
                {
                    s_fMrAptBySg = s_tMinionResume.GetField("AptitudeBySkillGroup", ALL);
                    s_fMrAptByRg = s_tMinionResume.GetField("AptitudeByRoleGroup", ALL);
                    if (s_tHashedString != null)
                        s_mMrSetAptitude = s_tMinionResume.GetMethod("SetAptitude", ALL, null,
                            new Type[] { s_tHashedString, typeof(float) }, null);
                    try { s_mMrUpdateMorale = s_tMinionResume.GetMethod("UpdateMorale", ALL, null, Type.EmptyTypes, null); } catch { }
                    try { s_mMrUpdateExpectations = s_tMinionResume.GetMethod("UpdateExpectations", ALL, null, Type.EmptyTypes, null); } catch { }
                    try { s_mMrUngrantSkill = s_tMinionResume.GetMethod("UngrantSkill", ALL, null, new Type[] { typeof(string) }, null); } catch { }
                }

                // 特质副作用清理 & 游戏 UI 实时刷新反射（全量 null-safe，独立 try 隔离）
                try
                {
                    s_tChoreConsumer = s_asmCs.GetType("ChoreConsumer", false);
                    s_tChoreGroup = s_asmCs.GetType("ChoreGroup", false);
                    if (s_tChoreConsumer != null && s_tChoreGroup != null)
                        s_mCcSetPermittedByTraits = s_tChoreConsumer.GetMethod("SetPermittedByTraits", ALL, null, new Type[] { s_tChoreGroup, typeof(bool) }, null);
                }
                catch { }
                try
                {
                    Type tDrv = s_asmCs.GetType("ChoreDriver", false);
                    if (tDrv != null)
                        s_mDriverGetCurChore = tDrv.GetMethod("GetCurrentChore", ALL, null, Type.EmptyTypes, null);
                    Type tCh = s_asmCs.GetType("Chore", false);
                    if (tCh != null)
                        s_pChoreChoreType = tCh.GetProperty("choreType", ALL);
                    Type tCt = s_asmCs.GetType("ChoreType", false);
                    if (tCt != null)
                        s_pChoreTypeGroups = tCt.GetProperty("groups", ALL);
                }
                catch { }
                try
                {
                    s_tStateMachineComp = s_asmCs.GetType("StateMachineComponent", false)
                        ?? (s_asmFp != null ? s_asmFp.GetType("StateMachineComponent", false) : null);
                    if (s_tStateMachineComp != null)
                        s_mSmcGetSmi = s_tStateMachineComp.GetMethod("GetSMI", ALL, null, Type.EmptyTypes, null);
                    Type tSmcLocal = s_asmCs.GetType("StateMachineController", false)
                        ?? (s_asmFp != null ? s_asmFp.GetType("StateMachineController", false) : null);
                    if (tSmcLocal != null)
                        s_fSmcStateMachines = tSmcLocal.GetField("stateMachines", ALL);
                    Type tSmiBaseLocal = s_asmCs.GetType("StateMachine+Instance", false)
                        ?? (s_asmFp != null ? s_asmFp.GetType("StateMachine+Instance", false) : null);
                    if (tSmiBaseLocal != null)
                        s_mSmiStopSm = tSmiBaseLocal.GetMethod("StopSM", ALL, null, new Type[] { typeof(string) }, null);
                }
                catch { }
                try
                {
                    s_tEffects = s_asmCs.GetType("Klei.AI.Effects", false);
                    s_tEffect = s_asmCs.GetType("Klei.AI.Effect", false);
                    if (s_tDb != null) s_fDbEffects = FindFieldChain(s_tDb, "effects");
                    if (s_tEffects != null && s_tEffect != null)
                        s_mEffectsRemoveImmunity = s_tEffects.GetMethod("RemoveImmunity", ALL, null, new Type[] { s_tEffect, typeof(string) }, null);
                }
                catch { }
                try
                {
                    s_tKAnimCtrlBase = s_asmCs.GetType("KAnimControllerBase", false);
                    Type tKAnimFile = s_asmCs.GetType("KAnimFile", false);
                    if (s_tAssets != null && s_tHashedString != null)
                        s_mAssetsGetAnim = s_tAssets.GetMethod("GetAnim", ALL, null, new Type[] { s_tHashedString }, null);
                    if (s_tKAnimCtrlBase != null && tKAnimFile != null)
                        s_mKAnimRemoveOverrides = s_tKAnimCtrlBase.GetMethod("RemoveAnimOverrides", ALL, null, new Type[] { tKAnimFile }, null);
                }
                catch { }
                try
                {
                    s_tMgmtMenuUi = s_asmCs.GetType("ManagementMenu", false);
                    if (s_tMgmtMenuUi != null)
                    {
                        s_fMgmtMenuInst = s_tMgmtMenuUi.GetField("Instance", ALL);
                        s_fMgmtMenuSkillsScreen = s_tMgmtMenuUi.GetField("skillsScreen", ALL);
                    }
                    Type tSs = s_asmCs.GetType("SkillsScreen", false);
                    if (tSs != null)
                    {
                        s_fSkillsScreenDirty = tSs.GetField("dirty", ALL);
                        s_fSkillsScreenRows = tSs.GetField("rows", ALL);
                        s_mSkillsScreenRefreshAll = tSs.GetMethod("RefreshAll", ALL, null, Type.EmptyTypes, null);
                    }
                    s_tSkillMinionWidget = s_asmCs.GetType("SkillMinionWidget", false);
                    if (s_tSkillMinionWidget != null)
                        s_mSmwRefresh = s_tSkillMinionWidget.GetMethod("Refresh", ALL, null, Type.EmptyTypes, null);
                }
                catch { }
                try
                {
                    s_tCrewJobsScreen = s_asmCs.GetType("CrewJobsScreen", false);
                    if (s_tCrewJobsScreen != null)
                    {
                        s_fCrewJobsInst = s_tCrewJobsScreen.GetField("Instance", ALL);
                        s_fCrewJobsDirty = s_tCrewJobsScreen.GetField("dirty", ALL);
                        s_mCrewJobsRefresh = s_tCrewJobsScreen.GetMethod("Refresh", ALL, null, Type.EmptyTypes, null);
                    }
                }
                catch { }
                try
                {
                    s_tDetailsScreen = s_asmCs.GetType("DetailsScreen", false);
                    if (s_tDetailsScreen != null)
                    {
                        s_fDetailsInst = s_tDetailsScreen.GetField("Instance", ALL);
                        s_pDetailsTarget = s_tDetailsScreen.GetProperty("target", ALL);
                        if (s_tGameObject != null)
                            s_mDetailsRefresh = s_tDetailsScreen.GetMethod("Refresh", ALL, null, new Type[] { s_tGameObject }, null);
                    }
                    s_tMinionPersPanel = s_asmCs.GetType("MinionPersonalityPanel", false);
                    if (s_tMinionPersPanel != null)
                        s_mMppRefresh = s_tMinionPersPanel.GetMethod("Refresh", ALL, null, Type.EmptyTypes, null);
                }
                catch { }

                if (s_tDlcManager == null) s_tDlcManager = s_asmFp.GetType("DlcManager", false);
                if (s_tDlcManager != null)
                {
                    s_fDlc3Id = s_tDlcManager.GetField("DLC3_ID", ALL);
                    s_mDlcIsContentActive = s_tDlcManager.GetMethod("IsContentActive", ALL, null, new Type[] { typeof(string) }, null);
                }
                if (s_tGame != null)
                    s_mGameIsDlcActive = s_tGame.GetMethod("IsDlcActiveForCurrentSave", ALL, null, new Type[] { typeof(string) }, null);

                if (s_tImmigration != null)
                {
                    s_fImmigAvail = s_tImmigration.GetField("bImmigrantAvailable", ALL);
                    s_pImmigAvail = s_tImmigration.GetProperty("ImmigrantsAvailable", ALL);
                    s_mImmigAvail = s_tImmigration.GetMethod("get_ImmigrantsAvailable", ALL, null, Type.EmptyTypes, null);
                }

                InitLogisticsReflection();
                InitOverlayReflection();
                InitScreenReflection();

                s_inSaveResolved = true;
                return true;
            }
            catch
            {
                return false;
            }
        }

        static IList GetComponentItems(FieldInfo field)
        {
            if (field == null) return null;
            object compList = field.GetValue(null);
            if (compList == null) return null;
            PropertyInfo pItems = compList.GetType().GetProperty("Items", ALL);
            return pItems != null ? (pItems.GetValue(compList, null) as IList) : null;
        }

        static IList GetLiveMinions()
        {
            return GetComponentItems(s_fCompLiveMinions);
        }

        static object GetUnityComponent(object compOrGo, Type compType)
        {
            if (!IsUnityAlive(compOrGo) || compType == null) return null;
            try
            {
                if (s_tGameObject != null && s_tGameObject.IsInstanceOfType(compOrGo))
                    return s_mGoGetComp != null ? s_mGoGetComp.Invoke(compOrGo, new object[] { compType }) : null;
                if (s_tComponent != null && s_tComponent.IsInstanceOfType(compOrGo))
                    return s_mGetComponent != null ? s_mGetComponent.Invoke(compOrGo, new object[] { compType }) : null;
            }
            catch { }
            return null;
        }

        static string ReadPrefabName(object obj)
        {
            if (!IsUnityAlive(obj) || s_tKPrefabId == null) return "";
            try
            {
                object kpid = GetUnityComponent(obj, s_tKPrefabId);
                if (!IsUnityAlive(kpid) || s_fPrefabTag == null) return "";
                object tag = s_fPrefabTag.GetValue(kpid);
                if (tag == null || s_pTagName == null) return "";
                return s_pTagName.GetValue(tag, null) as string ?? "";
            }
            catch { return ""; }
        }

        static string CmdAchievementState()
        {
            bool debug = false, sandbox = false;
            object game = GetGameInstance();
            if (game != null && s_fGameDebugWasUsed != null)
            {
                try { debug = (bool)s_fGameDebugWasUsed.GetValue(game); } catch { }
            }
            if (s_fSaveGameInstance != null && s_fSaveSandboxEnabled != null)
            {
                try
                {
                    object saveGame = s_fSaveGameInstance.GetValue(null);
                    if (saveGame != null) sandbox = (bool)s_fSaveSandboxEnabled.GetValue(saveGame);
                }
                catch { }
            }
            return string.Format(CultureInfo.InvariantCulture, "OK debug:{0} sandbox:{1}", debug ? 1 : 0, sandbox ? 1 : 0);
        }

        sealed class DiagWorldAcc
        {
            public int WorldId;
            public string Name;
            public int Loose;
            public int Critters;
            public int Dupes;
            public int Conduits;
            public int DensestCell = -1;
            public int DensestCount;
            public Dictionary<int, int> CellCounts = new Dictionary<int, int>();
        }

        sealed class DiagDebrisAcc
        {
            public string PrefabId;
            public string DisplayName;
            public int Count;
            public float TotalKg;
        }

        static int ReadObjCell(object obj, int gridW, int gridC)
        {
            if (obj == null) return -1;
            try
            {
                if (s_tPickupable != null && s_tPickupable.IsInstanceOfType(obj) && s_pPickupCachedCell != null)
                {
                    int cc = Convert.ToInt32(s_pPickupCachedCell.GetValue(obj, null));
                    if (cc >= 0 && cc < gridC) return cc;
                }
                if (s_pCompTransform != null && s_mTrGetPos != null && s_mGridPosToCell != null)
                {
                    object tr = s_pCompTransform.GetValue(obj, null);
                    object pos = tr != null ? s_mTrGetPos.Invoke(tr, null) : null;
                    if (pos != null)
                    {
                        int c = (int)s_mGridPosToCell.Invoke(null, new object[] { pos });
                        if (c >= 0 && c < gridC) return c;
                    }
                }
            }
            catch { }
            return -1;
        }

        static int ReadObjWorldId(object obj, byte[] worldIdx, int gridW, int gridC)
        {
            if (obj == null) return -1;
            if (s_mGetMyWorldId != null)
            {
                try
                {
                    int w = (int)s_mGetMyWorldId.Invoke(null, new object[] { obj });
                    if (w >= 0 && w < 255) return w;
                }
                catch { }
            }
            if (worldIdx != null)
            {
                int c = ReadObjCell(obj, gridW, gridC);
                if (c >= 0 && c < worldIdx.Length && worldIdx[c] != 255) return worldIdx[c];
            }
            return -1;
        }

        static string ReadEntityFriendlyName(object obj, string fallbackId)
        {
            try
            {
                if (s_tKSelectable != null && s_mGetComponent != null && s_mKSelectGetName != null)
                {
                    object ks = s_mGetComponent.Invoke(obj, new object[] { s_tKSelectable });
                    if (ks != null)
                    {
                        string kn = CleanRichText(s_mKSelectGetName.Invoke(ks, null) as string);
                        if (!string.IsNullOrEmpty(kn) && !string.Equals(kn, fallbackId, StringComparison.OrdinalIgnoreCase))
                            return kn.Replace('\t', ' ').Replace('\r', ' ').Replace('\n', ' ');
                    }
                }
            }
            catch { }
            return string.IsNullOrEmpty(fallbackId) ? "未知物品" : fallbackId.Replace('\t', ' ').Replace('\r', ' ').Replace('\n', ' ');
        }

        static string CmdDiagnostics()
        {
            int loose = 0, pickupTotal = 0, critters = 0, flyingCritters = 0, jetpacks = 0, dupes = 0;
            int gridW = s_fGridW != null ? (int)s_fGridW.GetValue(null) : 0;
            int gridC = s_fGridC != null ? (int)s_fGridC.GetValue(null) : 0;
            byte[] worldIdx = s_fGridWorldIdx != null ? (s_fGridWorldIdx.GetValue(null) as byte[]) : null;

            Dictionary<int, DiagWorldAcc> worldsById = new Dictionary<int, DiagWorldAcc>();
            if (s_fClusterMgrInst != null && s_pClusterWorldContainers != null)
            {
                try
                {
                    object cm = s_fClusterMgrInst.GetValue(null);
                    IList wcs = cm != null ? (s_pClusterWorldContainers.GetValue(cm, null) as IList) : null;
                    if (wcs != null)
                    {
                        for (int i = 0; i < wcs.Count; i++)
                        {
                            object wc = wcs[i];
                            if (wc == null) continue;
                            bool isInterior = false;
                            if (s_pWorldIsModuleInterior != null)
                            {
                                try { isInterior = (bool)s_pWorldIsModuleInterior.GetValue(wc, null); } catch { }
                            }
                            if (isInterior) continue;
                            int wid = s_fWorldId != null ? (int)s_fWorldId.GetValue(wc) : i;
                            int ox, oy;
                            string wn = GetWorldDisplayNameSafe(wid, out ox, out oy);
                            worldsById[wid] = new DiagWorldAcc { WorldId = wid, Name = wn };
                        }
                    }
                }
                catch { }
            }

            Dictionary<string, DiagDebrisAcc> debrisByType = new Dictionary<string, DiagDebrisAcc>(StringComparer.OrdinalIgnoreCase);

            IList pickups = GetComponentItems(s_fCompPickupables);
            if (pickups != null)
            {
                for (int i = 0; i < pickups.Count; i++)
                {
                    object p = pickups[i];
                    if (p == null) continue;
                    pickupTotal++;
                    bool stored = false, absorbed = false;
                    if (s_pPickupStorage != null) stored = s_pPickupStorage.GetValue(p, null) != null;
                    if (s_pPickupWasAbsorbed != null)
                    {
                        try { absorbed = (bool)s_pPickupWasAbsorbed.GetValue(p, null); } catch { }
                    }
                    if (stored || absorbed) continue;

                    loose++;
                    int cell = ReadObjCell(p, gridW, gridC);
                    int wid = (worldIdx != null && cell >= 0 && cell < worldIdx.Length && worldIdx[cell] != 255)
                        ? (int)worldIdx[cell]
                        : ReadObjWorldId(p, worldIdx, gridW, gridC);
                    DiagWorldAcc wacc;
                    if (wid >= 0 && worldsById.TryGetValue(wid, out wacc))
                    {
                        wacc.Loose++;
                        if (cell >= 0)
                        {
                            int prev;
                            wacc.CellCounts.TryGetValue(cell, out prev);
                            int next = prev + 1;
                            wacc.CellCounts[cell] = next;
                            if (next > wacc.DensestCount)
                            {
                                wacc.DensestCount = next;
                                wacc.DensestCell = cell;
                            }
                        }
                    }

                    string pid = ReadPrefabName(p);
                    float massKg = 0f;
                    try
                    {
                        if (s_pPickupPrimaryElem != null && s_pPeMass != null)
                        {
                            object pe = s_pPickupPrimaryElem.GetValue(p, null);
                            if (pe != null) massKg = (float)s_pPeMass.GetValue(pe, null);
                        }
                    }
                    catch { }

                    string key = string.IsNullOrEmpty(pid) ? "unknown" : pid;
                    DiagDebrisAcc dacc;
                    if (!debrisByType.TryGetValue(key, out dacc))
                    {
                        dacc = new DiagDebrisAcc
                        {
                            PrefabId = key,
                            DisplayName = ReadEntityFriendlyName(p, key)
                        };
                        debrisByType[key] = dacc;
                    }
                    dacc.Count++;
                    dacc.TotalKg += Math.Max(0f, massKg);
                }
            }

            IList brains = GetComponentItems(s_fCompBrains);
            if (brains != null)
            {
                for (int i = 0; i < brains.Count; i++)
                {
                    object b = brains[i];
                    if (b == null) continue;
                    string prefab = ReadPrefabName(b).ToLowerInvariant();
                    if (prefab.Contains("minion") || prefab.Contains("robot")) continue;
                    critters++;
                    if (prefab.Contains("moo") || prefab.Contains("puft") || prefab.Contains("bee") || prefab.Contains("lightbug"))
                        flyingCritters++;
                    int wid = ReadObjWorldId(b, worldIdx, gridW, gridC);
                    DiagWorldAcc wacc;
                    if (wid >= 0 && worldsById.TryGetValue(wid, out wacc)) wacc.Critters++;
                }
            }

            IList minions = GetLiveMinions();
            if (minions != null)
            {
                dupes = minions.Count;
                for (int i = 0; i < minions.Count; i++)
                {
                    int wid = ReadObjWorldId(minions[i], worldIdx, gridW, gridC);
                    DiagWorldAcc wacc;
                    if (wid >= 0 && worldsById.TryGetValue(wid, out wacc)) wacc.Dupes++;
                }
            }

            IList assignables = GetComponentItems(s_fCompAssignableItems);
            if (assignables != null)
            {
                for (int i = 0; i < assignables.Count; i++)
                {
                    string prefab = ReadPrefabName(assignables[i]).ToLowerInvariant();
                    if (prefab.Contains("jet_suit") || prefab.Contains("jetsuit") || prefab.Contains("jetpack"))
                        jetpacks++;
                }
            }

            int conduits = 0;
            object game = GetGameInstance();
            if (game != null)
            {
                FieldInfo[] flowFields = new FieldInfo[] { s_fLiquidConduitFlow, s_fGasConduitFlow };
                for (int fi = 0; fi < flowFields.Length; fi++)
                {
                    if (flowFields[fi] == null) continue;
                    object flow = flowFields[fi].GetValue(game);
                    if (flow == null || s_fConduitSoaInfo == null) continue;
                    object soa = s_fConduitSoaInfo.GetValue(flow);
                    if (soa == null) continue;
                    if (s_pSoaNumEntries != null)
                        conduits += Convert.ToInt32(s_pSoaNumEntries.GetValue(soa, null));
                    if (s_fSoaCells != null && worldIdx != null)
                    {
                        IList cList = s_fSoaCells.GetValue(soa) as IList;
                        if (cList != null)
                        {
                            for (int ci = 0; ci < cList.Count; ci++)
                            {
                                int cc = (int)cList[ci];
                                if (cc >= 0 && cc < worldIdx.Length && worldIdx[cc] != 255)
                                {
                                    DiagWorldAcc wacc;
                                    if (worldsById.TryGetValue(worldIdx[cc], out wacc)) wacc.Conduits++;
                                }
                            }
                        }
                    }
                }
            }

            float mixRatio = SampleMixingRatio();
            StringBuilder sb = new StringBuilder(1024);
            sb.AppendFormat(CultureInfo.InvariantCulture,
                "OK diag loose:{0} pickups:{1} critters:{2} flying:{3} jetpacks:{4} dupes:{5} conduits:{6} worlds:{7} mix:{8:0.####}",
                loose, pickupTotal, critters, flyingCritters, jetpacks, dupes, conduits, worldsById.Count, mixRatio);

            List<DiagWorldAcc> wList = new List<DiagWorldAcc>(worldsById.Values);
            wList.Sort((a, b) => b.Loose.CompareTo(a.Loose));
            for (int i = 0; i < wList.Count; i++)
            {
                DiagWorldAcc w = wList[i];
                sb.AppendFormat(CultureInfo.InvariantCulture,
                    "\nWORLD\t{0}\t{1}\t{2}\t{3}\t{4}\t{5}\t{6}\t{7}",
                    w.WorldId, w.Name, w.Loose, w.Critters, w.Dupes, w.Conduits, w.DensestCell, w.DensestCount);
            }

            List<DiagDebrisAcc> dList = new List<DiagDebrisAcc>(debrisByType.Values);
            dList.Sort((a, b) => b.Count.CompareTo(a.Count));
            int topCount = Math.Min(10, dList.Count);
            for (int i = 0; i < topCount; i++)
            {
                DiagDebrisAcc d = dList[i];
                sb.AppendFormat(CultureInfo.InvariantCulture,
                    "\nDEBRIS\t{0}\t{1}\t{2}\t{3:0.##}",
                    d.PrefabId, d.DisplayName, d.Count, d.TotalKg);
            }
            return sb.ToString();
        }

        static string CmdMergeDebris(string arg)
        {
            if (s_tPickupable == null || s_mPickupTryAbsorb == null || s_pPickupCachedCell == null ||
                s_pPickupPrimaryElem == null || s_fPeElementId == null)
                return "ERR no-pickup-api";

            int filterWorld = -1;
            if (!string.IsNullOrEmpty(arg)) int.TryParse(arg.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out filterWorld);
            byte[] worldIdx = s_fGridWorldIdx != null ? (s_fGridWorldIdx.GetValue(null) as byte[]) : null;
            int gridW = s_fGridW != null ? (int)s_fGridW.GetValue(null) : 0;
            int gridC = s_fGridC != null ? (int)s_fGridC.GetValue(null) : 0;

            IList rawPickups = GetComponentItems(s_fCompPickupables);
            if (rawPickups == null) return "OK merged:0 groups:0 remaining:0";

            // Snapshot list first so TryAbsorb destroying items never invalidates iteration
            List<object> snapshot = new List<object>(rawPickups.Count);
            for (int i = 0; i < rawPickups.Count; i++)
                if (rawPickups[i] != null) snapshot.Add(rawPickups[i]);

            Dictionary<string, List<object>> buckets = new Dictionary<string, List<object>>(StringComparer.Ordinal);
            for (int i = 0; i < snapshot.Count; i++)
            {
                object p = snapshot[i];
                try
                {
                    if (s_pPickupStorage != null && s_pPickupStorage.GetValue(p, null) != null) continue;
                    if (s_pPickupWasAbsorbed != null && (bool)s_pPickupWasAbsorbed.GetValue(p, null)) continue;
                    if (s_fPickupAbsorbable != null && !(bool)s_fPickupAbsorbable.GetValue(p)) continue;
                    if (s_pPickupPreventAbsorb != null && (bool)s_pPickupPreventAbsorb.GetValue(p, null)) continue;

                    int cell = ReadObjCell(p, gridW, gridC);
                    if (cell < 0 || cell >= gridC) continue;
                    if (filterWorld >= 0 && (worldIdx == null || cell >= worldIdx.Length || worldIdx[cell] != filterWorld))
                        continue;

                    object pe = s_pPickupPrimaryElem.GetValue(p, null);
                    if (pe == null) continue;
                    int elemHash = Convert.ToInt32(s_fPeElementId.GetValue(pe));
                    string pid = ReadPrefabName(p);
                    if (string.IsNullOrEmpty(pid)) continue;

                    string key = cell.ToString(CultureInfo.InvariantCulture) + "|" + pid + "|" + elemHash.ToString(CultureInfo.InvariantCulture);
                    List<object> grp;
                    if (!buckets.TryGetValue(key, out grp))
                    {
                        grp = new List<object>(4);
                        buckets[key] = grp;
                    }
                    grp.Add(p);
                }
                catch { }
            }

            int removed = 0;
            int groupsMerged = 0;
            foreach (List<object> grp in buckets.Values)
            {
                if (grp.Count < 2) continue;
                bool thisGroupMerged = false;
                List<object> anchors = new List<object>(2);
                anchors.Add(grp[0]);
                for (int i = 1; i < grp.Count; i++)
                {
                    object cand = grp[i];
                    bool absorbed = false;
                    for (int a = 0; a < anchors.Count; a++)
                    {
                        try
                        {
                            object anchor = anchors[a];
                            if (s_pPickupWasAbsorbed != null && (bool)s_pPickupWasAbsorbed.GetValue(anchor, null)) continue;
                            bool ok = (bool)s_mPickupTryAbsorb.Invoke(anchor, new object[] { cand, true, false });
                            if (ok)
                            {
                                absorbed = true;
                                removed++;
                                thisGroupMerged = true;
                                break;
                            }
                        }
                        catch { }
                    }
                    if (!absorbed) anchors.Add(cand);
                }
                if (thisGroupMerged) groupsMerged++;
            }

            int remaining = 0;
            IList after = GetComponentItems(s_fCompPickupables);
            if (after != null)
            {
                for (int i = 0; i < after.Count; i++)
                {
                    object p = after[i];
                    if (p == null) continue;
                    bool stored = s_pPickupStorage != null && s_pPickupStorage.GetValue(p, null) != null;
                    bool abs = false;
                    if (s_pPickupWasAbsorbed != null)
                    {
                        try { abs = (bool)s_pPickupWasAbsorbed.GetValue(p, null); } catch { }
                    }
                    if (!stored && !abs) remaining++;
                }
            }

            return string.Format(CultureInfo.InvariantCulture,
                "OK merged:{0} groups:{1} remaining:{2}", removed, groupsMerged, remaining);
        }

        static string CmdFocusCell(string arg)
        {
            string[] a = (arg ?? "").Split(new char[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            if (a.Length < 2) return "ERR args";
            int wid, cell;
            if (!int.TryParse(a[0], out wid) || !int.TryParse(a[1], out cell)) return "ERR args";
            if (!IsValidGameCell(cell)) return "ERR bad-cell";
            if (s_fGridW == null || s_cVec3F3 == null || s_fCamCtrlInst == null || s_mCamSetTargetPos == null)
                return "ERR no-camera";
            int width = (int)s_fGridW.GetValue(null);
            if (width <= 0) return "ERR grid";

            try
            {
                if (wid >= 0 && s_fClusterMgrInst != null && s_mClusterSetActiveWorld != null)
                {
                    object cm = s_fClusterMgrInst.GetValue(null);
                    if (cm != null) s_mClusterSetActiveWorld.Invoke(cm, new object[] { wid });
                }
            }
            catch { }

            object cam = s_fCamCtrlInst.GetValue(null);
            if (cam == null) return "ERR no-camera";
            object pos = s_cVec3F3.Invoke(new object[] { (cell % width) + 0.5f, (cell / width) + 0.5f, 0f });
            s_mCamSetTargetPos.Invoke(cam, new object[] { pos, 10f, true });
            return "OK focus:" + cell;
        }

        static string CmdFocusXY(string arg)
        {
            string[] a = (arg ?? "").Split(new char[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            if (a.Length < 2) return "ERR args";
            if (s_fGridW == null) return "ERR grid";
            int width = (int)s_fGridW.GetValue(null);
            if (width <= 0) return "ERR grid";
            // 复核 FO-01：雷达/快捷定位传两参全图 Grid 坐标（CellX/CellY）；转 cell 并按
            // Grid.WorldIdx 选中对应世界，再走 CmdFocusCell。三参形式保留给本地坐标调用方。
            if (a.Length == 2)
            {
                int gx, gy;
                if (!int.TryParse(a[0], out gx) || !int.TryParse(a[1], out gy)) return "ERR args";
                if (gx < 0 || gy < 0 || gx >= width) return "ERR bad-cell";
                int cell = gy * width + gx;
                if (cell < 0 || !IsValidGameCell(cell)) return "ERR bad-cell";
                int wid = -1;
                try
                {
                    byte[] wi = s_fGridWorldIdx != null ? (s_fGridWorldIdx.GetValue(null) as byte[]) : null;
                    if (wi != null && cell < wi.Length) wid = (int)wi[cell];
                }
                catch { }
                return CmdFocusCell(string.Format(CultureInfo.InvariantCulture, "{0} {1}", wid, cell));
            }
            if (a.Length < 3) return "ERR args";
            int wid3, lx, ly;
            if (!int.TryParse(a[0], out wid3) || !int.TryParse(a[1], out lx) || !int.TryParse(a[2], out ly))
                return "ERR args";
            int ox = 0, oy = 0;
            if (wid3 >= 0) GetWorldDisplayNameSafe(wid3, out ox, out oy);
            int gx3 = ox + lx;
            int gy3 = oy + ly;
            if (gx3 < 0 || gy3 < 0 || gx3 >= width) return "ERR bad-cell";
            int cell3 = gy3 * width + gx3;
            return CmdFocusCell(string.Format(CultureInfo.InvariantCulture, "{0} {1}", wid3, cell3));
        }

        // ==================== 共享相机与世界辅助 ====================

        static object CamInstance()
        {
            if (s_fCamCtrlInst == null) return null;
            try { return s_fCamCtrlInst.GetValue(null); } catch { return null; }
        }

        static float ReadCamZoom(object cam)
        {
            try
            {
                if (cam != null && s_pCamOrthoSize != null)
                    return (float)s_pCamOrthoSize.GetValue(cam, null);
            }
            catch { }
            return 10f;
        }

        static bool ReadCamTarget(object cam, out float x, out float y)
        {
            x = 0f;
            y = 0f;
            try
            {
                if (cam == null || s_pCamTargetPos == null || s_fVec3X == null || s_fVec3Y == null) return false;
                object v = s_pCamTargetPos.GetValue(cam, null);
                if (v == null) return false;
                x = (float)s_fVec3X.GetValue(v);
                y = (float)s_fVec3Y.GetValue(v);
                return true;
            }
            catch { return false; }
        }

        // 相机真实中心：优先读 baseCamera.transform.position（跟随目标时 targetPos 可能是旧值），失败回退 targetPos
        static bool ReadCamCenter(object cam, out float x, out float y)
        {
            x = 0f;
            y = 0f;
            try
            {
                if (cam != null && s_fCamBaseCamera != null && s_pCompTransform != null && s_mTrGetPos != null &&
                    s_fVec3X != null && s_fVec3Y != null)
                {
                    object camComp = s_fCamBaseCamera.GetValue(cam);
                    if (camComp != null)
                    {
                        object tr = s_pCompTransform.GetValue(camComp, null);
                        object pos = tr != null ? s_mTrGetPos.Invoke(tr, null) : null;
                        if (pos != null)
                        {
                            x = (float)s_fVec3X.GetValue(pos);
                            y = (float)s_fVec3Y.GetValue(pos);
                            // (0,0) 通常是相机尚未初始化；回退到 targetPos，避免把镜头锚到世界原点
                            if (Math.Abs(x) > 0.0001f || Math.Abs(y) > 0.0001f) return true;
                        }
                    }
                }
            }
            catch { }
            return ReadCamTarget(cam, out x, out y);
        }

        static int ReadActiveWorldId()
        {
            try
            {
                if (s_pClusterActiveWorldId == null || s_fClusterMgrInst == null) return -1;
                object cm = s_fClusterMgrInst.GetValue(null);
                if (cm == null) return -1;
                return (int)s_pClusterActiveWorldId.GetValue(cm, null);
            }
            catch { return -1; }
        }

        // 目标格必须落在当前星球内，避免 SetTargetPos 内部触发 ActiveWorldStarWipe 跨星球过场
        static bool ResolveActiveCell(float x, float y, out int cell)
        {
            cell = -1;
            try
            {
                if (s_cVec3F3 == null || s_mGridPosToCell == null) return false;
                object pos = s_cVec3F3.Invoke(new object[] { x, y, -100f });
                cell = (int)s_mGridPosToCell.Invoke(null, new object[] { pos });
                if (s_mGridIsValidCell != null && !(bool)s_mGridIsValidCell.Invoke(null, new object[] { cell })) return false;
                int active = ReadActiveWorldId();
                if (active < 0) return false;
                byte[] wid = s_fGridWorldIdx != null ? (s_fGridWorldIdx.GetValue(null) as byte[]) : null;
                if (wid == null || cell < 0 || cell >= wid.Length) return false;
                return wid[cell] == (byte)active;
            }
            catch { return false; }
        }

        static float ReadCamAspect(object cam)
        {
            try
            {
                if (cam != null && s_fCamBaseCamera != null)
                {
                    object camComp = s_fCamBaseCamera.GetValue(cam);
                    if (camComp != null)
                    {
                        PropertyInfo pAsp = s_pCamAspect ?? camComp.GetType().GetProperty("aspect", ALL);
                        if (pAsp != null)
                        {
                            s_pCamAspect = pAsp;
                            float asp = (float)pAsp.GetValue(camComp, null);
                            if (asp >= 0.8f && asp <= 4.0f) return asp;
                        }
                    }
                }
            }
            catch { }
            try
            {
                InitScreenReflection();
                if (s_pScreenWidth != null && s_pScreenHeight != null)
                {
                    int sw = (int)s_pScreenWidth.GetValue(null, null);
                    int sh = (int)s_pScreenHeight.GetValue(null, null);
                    if (sw > 0 && sh > 0)
                    {
                        float asp = (float)sw / (float)sh;
                        if (asp >= 0.8f && asp <= 4.0f) return asp;
                    }
                }
            }
            catch { }
            return 16f / 9f;
        }

        static float ReadCamOrthoSizeLive(object cam)
        {
            try
            {
                if (cam != null && s_fCamBaseCamera != null)
                {
                    object camComp = s_fCamBaseCamera.GetValue(cam);
                    if (camComp != null)
                    {
                        PropertyInfo pOs = camComp.GetType().GetProperty("orthographicSize", ALL);
                        if (pOs != null)
                        {
                            float os = (float)pOs.GetValue(camComp, null);
                            if (os >= 1f && os <= 200f) return os;
                        }
                    }
                }
            }
            catch { }
            return ReadCamZoom(cam);
        }

        static float SampleMixingRatio()
        {
            if (s_fGridW == null || s_fGridC == null || s_fGridElemIdx == null || s_mGridGetElemIdx == null || s_fElements == null)
                return 0f;
            int width = (int)s_fGridW.GetValue(null);
            int count = (int)s_fGridC.GetValue(null);
            object idxer = s_fGridElemIdx.GetValue(null);
            IList elems = s_fElements.GetValue(null) as IList;
            if (width <= 0 || count <= 0 || idxer == null || elems == null || elems.Count == 0) return 0f;
            FieldInfo fState = elems[0].GetType().GetField("state", ALL);
            int[] states = new int[elems.Count];
            for (int i = 0; i < elems.Count; i++) states[i] = Convert.ToInt32(fState.GetValue(elems[i])) & 3;
            int stride = Math.Max(1, count / 20000);
            long edges = 0, mixed = 0;
            for (int c = 0; c < count; c += stride)
            {
                int x = c % width, y = c / width;
                ushort idx = (ushort)s_mGridGetElemIdx.Invoke(idxer, new object[] { c });
                if (idx >= states.Length || states[idx] == 3) continue;
                int[] neighbors = new int[2];
                neighbors[0] = x + 1 < width ? c + 1 : -1;
                neighbors[1] = y + 1 < count / width ? c + width : -1;
                for (int n = 0; n < 2; n++)
                {
                    int nc = neighbors[n];
                    if (nc < 0 || nc >= count) continue;
                    ushort ni = (ushort)s_mGridGetElemIdx.Invoke(idxer, new object[] { nc });
                    if (ni >= states.Length || states[ni] == 3) continue;
                    edges++;
                    if (ni != idx) mixed++;
                }
            }
            return edges > 0 ? mixed / (float)edges : 0f;
        }

        static void SetAmountMaxOrZero(object amounts, string id, bool toMax)
        {
            if (amounts == null || s_mAmountsGet == null || s_mAmtSetVal == null) return;
            object inst = s_mAmountsGet.Invoke(amounts, new object[] { id });
            if (inst == null) return;
            float val = 0f;
            if (toMax && s_mAmtGetMax != null) val = (float)s_mAmtGetMax.Invoke(inst, null);
            s_mAmtSetVal.Invoke(inst, new object[] { val });
        }

        static void ResetProtectionState()
        {
            s_dupeSafeHistory.Clear();
            s_dupeEntombDoorTicks.Clear();
            s_dupeTrappedTicks.Clear();
            s_dupeRescueCooldown.Clear();
            s_worldAnchorsCache.Clear();
            s_worldAnchorsTick = 0;
            s_protSaveReadyTicks = 0;
            s_rescueTotal = 0;
            s_rescueLastMsg = "";
            s_protLastGameObj = null;
        }

        static void TrackProtectionSaveTransition()
        {
            object cur = null;
            try { cur = GetGameInstanceSafe(); } catch { }
            if (s_protLastGameObj != null && !object.ReferenceEquals(cur, s_protLastGameObj))
                ResetProtectionState();
            s_protLastGameObj = cur;
        }

        static MethodInfo ResolveGridIndexerGetter(string fieldName, out FieldInfo fi)
        {
            fi = null;
            if (s_tGrid == null) return null;
            try
            {
                fi = s_tGrid.GetField(fieldName, ALL);
                if (fi == null || fi.FieldType == null || fi.FieldType.IsArray) return null;
                return fi.FieldType.GetMethod("get_Item", ALL, null, new Type[] { typeof(int) }, null);
            }
            catch { return null; }
        }

        static void EnsureProtectionReflection()
        {
            if (s_protReflTried) return;
            s_protReflTried = true;
            try
            {
                Type tAmtInst = s_asmCs.GetType("Klei.AI.AmountInstance", false);
                if (tAmtInst != null)
                {
                    PropertyInfo pVal = tAmtInst.GetProperty("value", ALL);
                    if (pVal != null) s_mAmtGetValue = pVal.GetGetMethod(true);
                    if (s_fAmtInstValue == null) s_fAmtInstValue = tAmtInst.GetField("value", ALL);
                }

                if (s_tGrid != null)
                {
                    Type[] oneInt = new Type[] { typeof(int) };
                    Type[] twoInt = new Type[] { typeof(int), typeof(int) };
                    s_mGridIsSolidCell = s_tGrid.GetMethod("IsSolidCell", ALL, null, oneInt, null);
                    s_mGridIsLiquid = s_tGrid.GetMethod("IsLiquid", ALL, null, oneInt, null);
                    s_mGridIsGas = s_tGrid.GetMethod("IsGas", ALL, null, oneInt, null);
                    s_mGridIsSubstantialLiquid = s_tGrid.GetMethod("IsSubstantialLiquid", ALL, null, new Type[] { typeof(int), typeof(float) }, null);
                    s_mGridIsValidCellInWorld = s_tGrid.GetMethod("IsValidCellInWorld", ALL, null, twoInt, null);
                    s_mGridCellAbove = s_tGrid.GetMethod("CellAbove", ALL, null, oneInt, null);
                    s_mGridCellBelow = s_tGrid.GetMethod("CellBelow", ALL, null, oneInt, null);
                    s_mGridGetCellDistance = s_tGrid.GetMethod("GetCellDistance", ALL, null, twoInt, null);
                    if (s_tComponent != null)
                        s_mGridPosToCellComp = s_tGrid.GetMethod("PosToCell", ALL, null, new Type[] { s_tComponent }, null);
                    Type tSceneLayer = s_asmCs.GetType("Grid+SceneLayer", false) ?? s_asmCs.GetType("SceneLayer", false);
                    if (tSceneLayer != null)
                    {
                        try { s_sceneLayerMove = Enum.Parse(tSceneLayer, "Move", false); } catch { }
                        if (s_sceneLayerMove != null)
                            s_mGridCellToPosCBC = s_tGrid.GetMethod("CellToPosCBC", ALL, null, new Type[] { typeof(int), tSceneLayer }, null);
                    }
                    s_mGridFoundationItem = ResolveGridIndexerGetter("Foundation", out s_fGridFoundation);
                    s_mGridHasLadderItem = ResolveGridIndexerGetter("HasLadder", out s_fGridHasLadder);
                    s_mGridHasPoleItem = ResolveGridIndexerGetter("HasPole", out s_fGridHasPole);
                    s_mGridHasDoorItem = ResolveGridIndexerGetter("HasDoor", out s_fGridHasDoor);
                    s_mGridDupeImpassableItem = ResolveGridIndexerGetter("DupeImpassable", out s_fGridDupeImpassable);
                    s_fGridElements = s_tGrid.GetField("Element", ALL);
                    if (s_fGridWorldIdx == null) s_fGridWorldIdx = s_tGrid.GetField("WorldIdx", ALL);
                    if (s_fGridTemp == null) s_fGridTemp = s_tGrid.GetField("Temperature", ALL);
                    if (s_fGridMass == null) s_fGridMass = s_tGrid.GetField("Mass", ALL);
                }

                Type tElem = s_asmCs.GetType("Element", false);
                if (tElem != null)
                {
                    s_pElemIsGas = tElem.GetProperty("IsGas", ALL);
                    s_pElemIsLiquid = tElem.GetProperty("IsLiquid", ALL);
                    if (s_mElemHasTag == null && s_tTag != null)
                        s_mElemHasTag = tElem.GetMethod("HasTag", ALL, null, new Type[] { s_tTag }, null);
                }

                if (s_tTag == null && s_asmFp != null) s_tTag = s_asmFp.GetType("Tag", false);
                if (s_tKPrefabId == null) s_tKPrefabId = s_asmCs.GetType("KPrefabID", false) ?? (s_asmFp != null ? s_asmFp.GetType("KPrefabID", false) : null);
                if (s_tKPrefabId != null && s_tTag != null && s_mKPrefabHasTag == null)
                    s_mKPrefabHasTag = s_tKPrefabId.GetMethod("HasTag", ALL, null, new Type[] { s_tTag }, null);

                Type tGameTags = s_asmCs.GetType("GameTags", false);
                if (tGameTags != null)
                {
                    s_tagDead = GetStaticFieldValSafe(tGameTags, "Dead");
                    s_tagStored = GetStaticFieldValSafe(tGameTags, "Stored");
                    s_tagStoredPrivate = GetStaticFieldValSafe(tGameTags, "StoredPrivate");
                    s_tagInTransitTube = GetStaticFieldValSafe(tGameTags, "InTransitTube");
                    s_tagMinionSelectPreview = GetStaticFieldValSafe(tGameTags, "MinionSelectPreview");
                    s_tagEntombed = GetStaticFieldValSafe(tGameTags, "Entombed");
                    s_tagIncapacitated = GetStaticFieldValSafe(tGameTags, "Incapacitated");
                    s_tagSuffocatingIncap = GetStaticFieldValSafe(tGameTags, "SuffocatingIncapacitated");
                    s_tagBreathable = GetStaticFieldValSafe(tGameTags, "Breathable");
                }

                s_tSmc = s_asmCs.GetType("StateMachineController", false)
                    ?? (s_asmFp != null ? s_asmFp.GetType("StateMachineController", false) : null);
                if (s_tSmc != null)
                {
                    s_mSmcGetSmiType = s_tSmc.GetMethod("GetSMI", ALL, null, new Type[] { typeof(Type) }, null);
                    MethodInfo[] smcMs = s_tSmc.GetMethods(ALL);
                    for (int i = 0; i < smcMs.Length; i++)
                    {
                        if (smcMs[i].Name == "GetAllSMI" && !smcMs[i].IsGenericMethodDefinition && smcMs[i].GetParameters().Length == 0)
                        {
                            s_mSmcGetAllSmi = smcMs[i];
                            break;
                        }
                    }
                }
                if (s_asmFp != null)
                {
                    Type tTransExt = s_asmFp.GetType("TransformExtensions", false);
                    Type tTr = ResolveUnityType("UnityEngine.Transform");
                    if (tTransExt != null && tTr != null && s_tVec3 != null)
                        s_mTransformExtSetPos = tTransExt.GetMethod("SetPosition", ALL, null, new Type[] { tTr, s_tVec3 }, null);
                }

                Type tSmiBase = s_asmCs.GetType("StateMachine+Instance", false)
                    ?? (s_asmFp != null ? s_asmFp.GetType("StateMachine+Instance", false) : null);
                if (tSmiBase != null)
                    s_mSmiGetCurrentState = tSmiBase.GetMethod("GetCurrentState", ALL, null, Type.EmptyTypes, null);

                s_tFallSmi = s_asmCs.GetType("FallMonitor+Instance", false);
                if (s_tFallSmi != null)
                {
                    s_fFallSafeCells = s_tFallSmi.GetField("safeCells", ALL);
                    s_mFallMoveToCell = s_tFallSmi.GetMethod("MoveToCell", ALL, null, new Type[] { typeof(int), typeof(bool) }, null);
                    s_mFallTeleportInWorld = s_tFallSmi.GetMethod("TeleportInWorld", ALL, null, new Type[] { typeof(int) }, null);
                    s_mFallIsValidNavCell = s_tFallSmi.GetMethod("IsValidNavCell", ALL, null, new Type[] { typeof(int) }, null);
                    s_mFallTryEntombedEscape = s_tFallSmi.GetMethod("TryEntombedEscape", ALL, null, Type.EmptyTypes, null);
                }

                s_tSuffSmi = s_asmCs.GetType("SuffocationMonitor+Instance", false);
                if (s_tSuffSmi != null)
                {
                    s_mSuffIsSuffocating = s_tSuffSmi.GetMethod("IsSuffocating", ALL, null, Type.EmptyTypes, null);
                    s_mSuffCanBreath = s_tSuffSmi.GetMethod("CanBreath", ALL, null, Type.EmptyTypes, null);
                    s_mSuffHasSuffocated = s_tSuffSmi.GetMethod("HasSuffocated", ALL, null, Type.EmptyTypes, null);
                }

                s_tScaldSmi = s_asmCs.GetType("ScaldingMonitor+Instance", false);
                if (s_tScaldSmi != null)
                {
                    s_mScaldIsScalding = s_tScaldSmi.GetMethod("IsScalding", ALL, null, Type.EmptyTypes, null);
                    s_mScaldIsScolding = s_tScaldSmi.GetMethod("IsScolding", ALL, null, Type.EmptyTypes, null);
                    s_mScaldResetAvg = s_tScaldSmi.GetMethod("ResetExternalTemperatureAverage", ALL, null, Type.EmptyTypes, null);
                }

                s_tHealth = s_asmCs.GetType("Health", false);
                if (s_tHealth != null)
                {
                    s_mHealthIsIncap = s_tHealth.GetMethod("IsIncapacitated", ALL, null, Type.EmptyTypes, null);
                    s_mHealthIsDefeated = s_tHealth.GetMethod("IsDefeated", ALL, null, Type.EmptyTypes, null);
                    s_mHealthOnRecover = s_tHealth.GetMethod("OnRecover", ALL, null, Type.EmptyTypes, null);
                    s_pHealthHitPoints = s_tHealth.GetProperty("hitPoints", ALL);
                    s_pHealthMaxHitPoints = s_tHealth.GetProperty("maxHitPoints", ALL);
                }

                s_tNavigator = s_asmCs.GetType("Navigator", false);
                if (s_tNavigator != null)
                {
                    s_mNavStop = s_tNavigator.GetMethod("Stop", ALL, null, new Type[] { typeof(bool), typeof(bool) }, null);
                    s_mNavUpdateProbe = s_tNavigator.GetMethod("UpdateProbe", ALL, null, new Type[] { typeof(bool) }, null);
                    s_mNavCanReachCell = s_tNavigator.GetMethod("CanReach", ALL, null, new Type[] { typeof(int) }, null);
                    Type tNavType = s_asmCs.GetType("NavType", false);
                    if (tNavType != null)
                    {
                        try { s_navTypeFloor = Enum.Parse(tNavType, "Floor", false); } catch { }
                        if (s_navTypeFloor != null)
                            s_mNavSetCurrentNavType = s_tNavigator.GetMethod("SetCurrentNavType", ALL, null, new Type[] { tNavType }, null);
                    }
                }

                if (s_tChoreDriver == null) s_tChoreDriver = s_asmCs.GetType("ChoreDriver", false);
                if (s_tChoreDriver != null && s_mDriverStopChore == null)
                    s_mDriverStopChore = s_tChoreDriver.GetMethod("StopChore", ALL, null, Type.EmptyTypes, null);

                s_tSuitEquipper = s_asmCs.GetType("SuitEquipper", false);
                if (s_tSuitEquipper != null)
                    s_mSuitIsWearingAirtight = s_tSuitEquipper.GetMethod("IsWearingAirtightSuit", ALL, null, Type.EmptyTypes, null);

                if (s_tSimHashes != null)
                {
                    try { s_simOxygenEnum = Enum.Parse(s_tSimHashes, "Oxygen", true); } catch { }
                }

                s_tBionicO2Smi = s_asmCs.GetType("BionicOxygenTankMonitor+Instance", false);
                if (s_tBionicO2Smi != null)
                {
                    s_pBionicO2Empty = s_tBionicO2Smi.GetProperty("IsEmpty", ALL);
                    s_pBionicO2Pct = s_tBionicO2Smi.GetProperty("OxygenPercentage", ALL);
                    s_pBionicO2Space = s_tBionicO2Smi.GetProperty("SpaceAvailableInTank", ALL);
                    if (s_tSimHashes != null)
                    {
                        s_mBionicO2AddGas = s_tBionicO2Smi.GetMethod("AddGas", ALL, null,
                            new Type[] { s_tSimHashes, typeof(float), typeof(float), typeof(byte), typeof(int) }, null);
                    }
                }

                s_tBionicBatSmi = s_asmCs.GetType("BionicBatteryMonitor+Instance", false);
                if (s_tBionicBatSmi != null)
                {
                    s_pBionicBatOnline = s_tBionicBatSmi.GetProperty("IsOnline", ALL);
                    s_pBionicBatCharge = s_tBionicBatSmi.GetProperty("CurrentCharge", ALL);
                    s_mBionicBatDebugAddCharge = s_tBionicBatSmi.GetMethod("DebugAddCharge", ALL, null, new Type[] { typeof(float) }, null);
                }

                if (s_tComponents != null)
                {
                    s_fCompTelepads = s_tComponents.GetField("Telepads", ALL);
                    s_fCompWarpReceivers = s_tComponents.GetField("WarpReceivers", ALL);
                    s_fCompRocketStations = s_tComponents.GetField("RocketControlStations", ALL);
                    s_fCompNormalBeds = s_tComponents.GetField("NormalBeds", ALL);
                }
            }
            catch { }
        }

        static object GetStaticFieldValSafe(Type t, string fieldName)
        {
            if (t == null) return null;
            try
            {
                FieldInfo f = t.GetField(fieldName, ALL);
                return f != null ? f.GetValue(null) : null;
            }
            catch { return null; }
        }

        static bool TryReadAmount(object amounts, string id, out object inst, out float val, out float max)
        {
            inst = null;
            val = 0f;
            max = 0f;
            if (amounts == null || s_mAmountsGet == null) return false;
            try
            {
                inst = s_mAmountsGet.Invoke(amounts, new object[] { id });
                if (inst == null) return false;
                if (s_mAmtGetValue != null)
                    val = Convert.ToSingle(s_mAmtGetValue.Invoke(inst, null), CultureInfo.InvariantCulture);
                else if (s_fAmtInstValue != null)
                    val = Convert.ToSingle(s_fAmtInstValue.GetValue(inst), CultureInfo.InvariantCulture);
                if (s_mAmtGetMax != null)
                    max = Convert.ToSingle(s_mAmtGetMax.Invoke(inst, null), CultureInfo.InvariantCulture);
                return true;
            }
            catch { return false; }
        }

        static bool TryGetAmountPct(object amounts, string id, out float pct)
        {
            pct = 1f;
            object inst;
            float val, max;
            if (!TryReadAmount(amounts, id, out inst, out val, out max) || max <= 0.0001f) return false;
            pct = val / max;
            if (pct < 0f) pct = 0f;
            if (pct > 1f) pct = 1f;
            return true;
        }

        static void SetAmountAtLeastPct(object amounts, string id, float minPct)
        {
            if (s_mAmtSetVal == null) return;
            object inst;
            float val, max;
            if (!TryReadAmount(amounts, id, out inst, out val, out max) || max <= 0.0001f) return;
            float target = max * minPct;
            if (val < target)
            {
                try { s_mAmtSetVal.Invoke(inst, new object[] { target }); } catch { }
            }
        }

        static object GetMinionSmi(object mi, Type smiType)
        {
            if (mi == null || smiType == null || s_tSmc == null) return null;
            try
            {
                object smc = GetUnityComponent(mi, s_tSmc);
                if (!IsUnityAlive(smc)) return null;
                if (s_mSmcGetSmiType != null)
                {
                    object smi = s_mSmcGetSmiType.Invoke(smc, new object[] { smiType });
                    if (smi != null && smiType.IsInstanceOfType(smi)) return smi;
                }
                if (s_mSmcGetAllSmi != null)
                {
                    IEnumerable list = s_mSmcGetAllSmi.Invoke(smc, null) as IEnumerable;
                    if (list != null)
                    {
                        foreach (object s in list)
                        {
                            if (s != null && smiType.IsInstanceOfType(s)) return s;
                        }
                    }
                }
            }
            catch { }
            return null;
        }

        static bool HasMinionTag(object kpid, object tag)
        {
            if (!IsUnityAlive(kpid) || tag == null || s_mKPrefabHasTag == null) return false;
            try { return (bool)s_mKPrefabHasTag.Invoke(kpid, new object[] { tag }); }
            catch { return false; }
        }

        static bool InvokeBoolSafe(MethodInfo m, object target, bool fallback)
        {
            if (m == null || target == null) return fallback;
            try { return (bool)m.Invoke(target, null); }
            catch { return fallback; }
        }

        static bool ReadGridBool(FieldInfo fi, MethodInfo mGetItem, int cell)
        {
            if (fi == null || mGetItem == null || cell < 0) return false;
            try
            {
                object idxObj = fi.GetValue(null);
                if (idxObj == null) return false;
                return (bool)mGetItem.Invoke(idxObj, new object[] { cell });
            }
            catch { return false; }
        }

        static bool IsSolidCellSafe(int cell)
        {
            if (!IsValidGameCell(cell)) return true;
            try
            {
                if (s_mGridIsSolidCell != null) return (bool)s_mGridIsSolidCell.Invoke(null, new object[] { cell });
            }
            catch { }
            return false;
        }

        static bool IsLiquidCellSafe(int cell)
        {
            if (!IsValidGameCell(cell)) return false;
            try
            {
                if (s_mGridIsLiquid != null) return (bool)s_mGridIsLiquid.Invoke(null, new object[] { cell });
            }
            catch { }
            return false;
        }

        static bool IsSubstantialLiquidSafe(int cell, float threshold)
        {
            if (!IsValidGameCell(cell)) return false;
            try
            {
                if (s_mGridIsSubstantialLiquid != null)
                    return (bool)s_mGridIsSubstantialLiquid.Invoke(null, new object[] { cell, threshold });
            }
            catch { }
            return IsLiquidCellSafe(cell);
        }

        static float ReadGridTempSafe(int cell)
        {
            if (!IsValidGameCell(cell) || s_fGridTemp == null || s_mGridGetTemp == null) return 295f;
            try
            {
                object idxObj = s_fGridTemp.GetValue(null);
                if (idxObj == null) return 295f;
                return Convert.ToSingle(s_mGridGetTemp.Invoke(idxObj, new object[] { cell }), CultureInfo.InvariantCulture);
            }
            catch { return 295f; }
        }

        static float ReadGridMassSafe(int cell)
        {
            if (!IsValidGameCell(cell) || s_fGridMass == null || s_mGridGetMass == null) return 0f;
            try
            {
                object idxObj = s_fGridMass.GetValue(null);
                if (idxObj == null) return 0f;
                return Convert.ToSingle(s_mGridGetMass.Invoke(idxObj, new object[] { cell }), CultureInfo.InvariantCulture);
            }
            catch { return 0f; }
        }

        static int ReadGridWorldIdx(int cell)
        {
            if (!IsValidGameCell(cell) || s_fGridWorldIdx == null) return -1;
            try
            {
                byte[] arr = s_fGridWorldIdx.GetValue(null) as byte[];
                if (arr != null && cell < arr.Length) return arr[cell];
            }
            catch { }
            return -1;
        }

        static bool IsValidCellInWorldSafe(int cell, int worldId)
        {
            if (!IsValidGameCell(cell)) return false;
            if (worldId < 0 || worldId == 255) return true;
            try
            {
                if (s_mGridIsValidCellInWorld != null)
                    return (bool)s_mGridIsValidCellInWorld.Invoke(null, new object[] { cell, worldId });
                return ReadGridWorldIdx(cell) == worldId;
            }
            catch { return false; }
        }

        static int CellAboveSafe(int cell)
        {
            if (s_mGridCellAbove != null)
            {
                try { return (int)s_mGridCellAbove.Invoke(null, new object[] { cell }); } catch { }
            }
            if (s_fGridW != null)
            {
                try { return cell + (int)s_fGridW.GetValue(null); } catch { }
            }
            return -1;
        }

        static int CellBelowSafe(int cell)
        {
            if (s_mGridCellBelow != null)
            {
                try { return (int)s_mGridCellBelow.Invoke(null, new object[] { cell }); } catch { }
            }
            if (s_fGridW != null)
            {
                try { return cell - (int)s_fGridW.GetValue(null); } catch { }
            }
            return -1;
        }

        static int CellDistanceSafe(int a, int b)
        {
            if (!IsValidGameCell(a) || !IsValidGameCell(b)) return 9999;
            if (s_mGridGetCellDistance != null)
            {
                try { return (int)s_mGridGetCellDistance.Invoke(null, new object[] { a, b }); } catch { }
            }
            if (s_fGridW != null)
            {
                try
                {
                    int w = (int)s_fGridW.GetValue(null);
                    if (w > 0) return Math.Abs((a % w) - (b % w)) + Math.Abs((a / w) - (b / w));
                }
                catch { }
            }
            return 9999;
        }

        static int GetMinionCell(object mi)
        {
            if (!IsUnityAlive(mi)) return -1;
            try
            {
                if (s_mGridPosToCellComp != null)
                    return (int)s_mGridPosToCellComp.Invoke(null, new object[] { mi });
                if (s_pCompTransform != null && s_mTrGetPos != null && s_mGridPosToCell != null)
                {
                    object tr = s_pCompTransform.GetValue(mi, null);
                    if (IsUnityAlive(tr))
                    {
                        object pos = s_mTrGetPos.Invoke(tr, null);
                        if (pos != null) return (int)s_mGridPosToCell.Invoke(null, new object[] { pos });
                    }
                }
            }
            catch { }
            return -1;
        }

        static int GetMinionWorldId(object mi, int footCell)
        {
            if (s_mGetMyWorldId != null && IsUnityAlive(mi))
            {
                try
                {
                    int wid = (int)s_mGetMyWorldId.Invoke(null, new object[] { mi });
                    if (wid >= 0 && wid < 255) return wid;
                }
                catch { }
            }
            return ReadGridWorldIdx(footCell);
        }

        static bool IsWorldModuleInterior(int worldId)
        {
            if (worldId < 0 || worldId == 255 || s_fClusterMgrInst == null || s_mClusterGetWorld == null || s_pWorldIsModuleInterior == null)
                return false;
            try
            {
                object cm = s_fClusterMgrInst.GetValue(null);
                if (cm == null) return false;
                object wc = s_mClusterGetWorld.Invoke(cm, new object[] { worldId });
                if (wc == null) return false;
                return (bool)s_pWorldIsModuleInterior.GetValue(wc, null);
            }
            catch { return false; }
        }

        static bool IsCellBreathableSafe(int cell)
        {
            if (!IsValidGameCell(cell) || s_fGridElements == null || s_tagBreathable == null || s_mElemHasTag == null)
                return false;
            try
            {
                Array elems = s_fGridElements.GetValue(null) as Array;
                if (elems == null || cell >= elems.Length) return false;
                object elem = elems.GetValue(cell);
                if (elem == null) return false;
                if (s_pElemIsGas != null && !(bool)s_pElemIsGas.GetValue(elem, null)) return false;
                if (!(bool)s_mElemHasTag.Invoke(elem, new object[] { s_tagBreathable })) return false;
                return ReadGridMassSafe(cell) >= 0.05f;
            }
            catch { return false; }
        }

        static bool IsFallMonitorEntombed(object fallSmi)
        {
            if (fallSmi == null || s_mSmiGetCurrentState == null) return false;
            try
            {
                object st = s_mSmiGetCurrentState.Invoke(fallSmi, null);
                if (st == null) return false;
                string sn = ReadMemberStr(st, "name");
                if (!string.IsNullOrEmpty(sn) && sn.IndexOf("entomb", StringComparison.OrdinalIgnoreCase) >= 0)
                    return true;
            }
            catch { }
            return false;
        }

        static bool IsCellSafeForDupe(int cell, int worldId, bool requireBreathable, bool requireTempSafe)
        {
            if (!IsValidCellInWorldSafe(cell, worldId)) return false;
            if (IsSolidCellSafe(cell)) return false;
            if (ReadGridBool(s_fGridDupeImpassable, s_mGridDupeImpassableItem, cell)) return false;
            int head = CellAboveSafe(cell);
            if (!IsValidCellInWorldSafe(head, worldId)) return false;
            if (IsSolidCellSafe(head)) return false;
            if (ReadGridBool(s_fGridDupeImpassable, s_mGridDupeImpassableItem, head)) return false;
            if (IsLiquidCellSafe(head)) return false;
            if (IsSubstantialLiquidSafe(cell, 0.35f)) return false;

            // Require footing or climbable structure
            int below = CellBelowSafe(cell);
            bool hasFooting = IsValidGameCell(below) && (IsSolidCellSafe(below)
                || ReadGridBool(s_fGridFoundation, s_mGridFoundationItem, below));
            bool climbable = ReadGridBool(s_fGridHasLadder, s_mGridHasLadderItem, cell)
                || ReadGridBool(s_fGridHasPole, s_mGridHasPoleItem, cell);
            if (!hasFooting && !climbable) return false;

            if (requireTempSafe)
            {
                float t = ReadGridTempSafe(cell);
                if (t < 273.15f || t > 328.15f) return false;
            }
            if (requireBreathable)
            {
                if (!IsCellBreathableSafe(cell) && !IsCellBreathableSafe(head)) return false;
            }
            return true;
        }

        static void RefillBionicBatteryIfNeeded(object mi, object amounts, bool forceBoost)
        {
            if (s_tBionicBatSmi == null) return;
            object batSmi = GetMinionSmi(mi, s_tBionicBatSmi);
            if (batSmi == null) return;
            try
            {
                float pct;
                bool lowAmt = TryGetAmountPct(amounts, "BionicInternalBattery", out pct) && pct < 0.80f;
                bool offline = s_pBionicBatOnline != null && !(bool)s_pBionicBatOnline.GetValue(batSmi, null);
                if ((forceBoost || lowAmt || offline) && s_mBionicBatDebugAddCharge != null)
                {
                    s_mBionicBatDebugAddCharge.Invoke(batSmi, new object[] { forceBoost ? 30000f : 40000f });
                }
            }
            catch { }
        }

        static void RefillBionicOxygenIfNeeded(object mi, float minPctTrigger)
        {
            if (s_tBionicO2Smi == null || s_mBionicO2AddGas == null || s_simOxygenEnum == null) return;
            object o2Smi = GetMinionSmi(mi, s_tBionicO2Smi);
            if (o2Smi == null) return;
            try
            {
                float pct = s_pBionicO2Pct != null ? Convert.ToSingle(s_pBionicO2Pct.GetValue(o2Smi, null), CultureInfo.InvariantCulture) : 1f;
                float space = s_pBionicO2Space != null ? Convert.ToSingle(s_pBionicO2Space.GetValue(o2Smi, null), CultureInfo.InvariantCulture) : 0f;
                if (pct < minPctTrigger && space > 0.5f)
                {
                    float add = Math.Min(space, 5f);
                    s_mBionicO2AddGas.Invoke(o2Smi, new object[] { s_simOxygenEnum, add, 295.15f, (byte)255, 0 });
                }
            }
            catch { }
        }

        static void AddAnchorFieldCells(FieldInfo fi)
        {
            IList items = GetComponentItems(fi);
            if (items == null) return;
            for (int i = 0; i < items.Count; i++)
            {
                object obj = items[i];
                if (!IsUnityAlive(obj)) continue;
                int c = GetMinionCell(obj);
                if (!IsValidGameCell(c)) continue;
                int wid = GetMinionWorldId(obj, c);
                if (wid < 0 || wid == 255) continue;
                List<int> list;
                if (!s_worldAnchorsCache.TryGetValue(wid, out list))
                {
                    list = new List<int>();
                    s_worldAnchorsCache[wid] = list;
                }
                if (!list.Contains(c)) list.Add(c);
            }
        }

        static void RefreshWorldAnchorsIfNeeded(bool force)
        {
            s_worldAnchorsTick++;
            if (!force && s_worldAnchorsCache.Count > 0 && (s_worldAnchorsTick & 3) != 0) return;
            s_worldAnchorsCache.Clear();
            AddAnchorFieldCells(s_fCompTelepads);
            AddAnchorFieldCells(s_fCompWarpReceivers);
            AddAnchorFieldCells(s_fCompRocketStations);
            AddAnchorFieldCells(s_fCompNormalBeds);
        }

        static void RecordDupeSafeCell(int id, int cell)
        {
            List<int> hist;
            if (!s_dupeSafeHistory.TryGetValue(id, out hist))
            {
                hist = new List<int>(8);
                s_dupeSafeHistory[id] = hist;
            }
            for (int i = hist.Count - 1; i >= 0; i--)
            {
                if (hist[i] == cell) { hist.RemoveAt(i); break; }
            }
            hist.Add(cell);
            while (hist.Count > 8) hist.RemoveAt(0);
        }

        static int SearchSpiralSafeCell(int originCell, int worldId, int maxRadius, bool requireBreathable, bool requireTempSafe)
        {
            if (s_fGridW == null) return -1;
            int w;
            try { w = (int)s_fGridW.GetValue(null); } catch { return -1; }
            if (w <= 0) return -1;
            int ox = originCell % w;
            int oy = originCell / w;
            for (int r = 1; r <= maxRadius; r++)
            {
                for (int dy = -r; dy <= r; dy++)
                {
                    int y = oy + dy;
                    if (y < 0) continue;
                    for (int dx = -r; dx <= r; dx++)
                    {
                        if (Math.Abs(dx) != r && Math.Abs(dy) != r) continue;
                        int x = ox + dx;
                        if (x < 0 || x >= w) continue;
                        int cand = y * w + x;
                        if (IsCellSafeForDupe(cand, worldId, requireBreathable, requireTempSafe))
                            return cand;
                    }
                }
            }
            return -1;
        }

        static int FindAnchorSafeCell(int worldId, bool requireBreathable, bool requireTempSafe)
        {
            List<int> anchors;
            if (!s_worldAnchorsCache.TryGetValue(worldId, out anchors) || anchors.Count == 0) return -1;
            for (int i = 0; i < anchors.Count; i++)
            {
                int ac = anchors[i];
                if (IsCellSafeForDupe(ac, worldId, requireBreathable, requireTempSafe)) return ac;
                int sp = SearchSpiralSafeCell(ac, worldId, 4, requireBreathable, requireTempSafe);
                if (sp >= 0) return sp;
            }
            return -1;
        }

        static int FindSafeRescueCell(int id, int originCell, int worldId, object fallSmi, int maxHistDist, int spiralRadius, bool requireBreathable, bool requireTempSafe)
        {
            // 1. Recent safe history
            List<int> hist;
            if (s_dupeSafeHistory.TryGetValue(id, out hist))
            {
                for (int i = hist.Count - 1; i >= 0; i--)
                {
                    int c = hist[i];
                    if (c == originCell) continue;
                    if (maxHistDist > 0 && CellDistanceSafe(originCell, c) > maxHistDist) continue;
                    if (IsCellSafeForDupe(c, worldId, requireBreathable, requireTempSafe)) return c;
                }
            }

            // 2. FallMonitor.safeCells
            if (fallSmi != null && s_fFallSafeCells != null)
            {
                try
                {
                    IList fCells = s_fFallSafeCells.GetValue(fallSmi) as IList;
                    if (fCells != null)
                    {
                        for (int i = fCells.Count - 1; i >= 0; i--)
                        {
                            int c = Convert.ToInt32(fCells[i], CultureInfo.InvariantCulture);
                            if (c == originCell) continue;
                            if (maxHistDist > 0 && CellDistanceSafe(originCell, c) > maxHistDist) continue;
                            if (IsCellSafeForDupe(c, worldId, requireBreathable, requireTempSafe)) return c;
                        }
                    }
                }
                catch { }
            }

            // 3. Spiral search around origin
            int spiral = SearchSpiralSafeCell(originCell, worldId, spiralRadius, requireBreathable, requireTempSafe);
            if (spiral >= 0) return spiral;

            // 4. Same-world anchors (Telepad / WarpReceiver / RocketControlStation / Bed)
            int anchor = FindAnchorSafeCell(worldId, requireBreathable, requireTempSafe);
            if (anchor >= 0) return anchor;

            // 5. Fallback relax breathable / temp requirement
            if (requireBreathable || requireTempSafe)
            {
                int relaxed = FindAnchorSafeCell(worldId, false, false);
                if (relaxed >= 0) return relaxed;
                relaxed = SearchSpiralSafeCell(originCell, worldId, spiralRadius + 2, false, false);
                if (relaxed >= 0) return relaxed;
            }

            // 6. Ultimate fallback: raw non-solid cell near origin
            if (s_fGridW != null)
            {
                try
                {
                    int w = (int)s_fGridW.GetValue(null);
                    if (w > 0)
                    {
                        int ox = originCell % w;
                        int oy = originCell / w;
                        for (int r = 1; r <= 6; r++)
                        {
                            for (int dy = -r; dy <= r; dy++)
                            {
                                int y = oy + dy;
                                if (y < 0) continue;
                                for (int dx = -r; dx <= r; dx++)
                                {
                                    int x = ox + dx;
                                    if (x < 0 || x >= w) continue;
                                    int cand = y * w + x;
                                    if (IsValidCellInWorldSafe(cand, worldId) && !IsSolidCellSafe(cand))
                                    {
                                        int h = CellAboveSafe(cand);
                                        if (IsValidCellInWorldSafe(h, worldId) && !IsSolidCellSafe(h)) return cand;
                                    }
                                }
                            }
                        }
                    }
                }
                catch { }
            }
            return -1;
        }

        static bool RescueMoveDupeToCell(object mi, object fallSmi, int targetCell, bool stopChore)
        {
            if (!IsUnityAlive(mi) || !IsValidGameCell(targetCell)) return false;
            try
            {
                object nav = s_tNavigator != null ? GetUnityComponent(mi, s_tNavigator) : null;
                if (IsUnityAlive(nav) && s_mNavStop != null)
                {
                    try { s_mNavStop.Invoke(nav, new object[] { false, true }); } catch { }
                }
                if (stopChore && s_tChoreDriver != null && s_mDriverStopChore != null)
                {
                    object drv = GetUnityComponent(mi, s_tChoreDriver);
                    if (IsUnityAlive(drv))
                    {
                        try { s_mDriverStopChore.Invoke(drv, null); } catch { }
                    }
                }

                bool moved = false;
                if (fallSmi != null && s_mFallMoveToCell != null)
                {
                    try { s_mFallMoveToCell.Invoke(fallSmi, new object[] { targetCell, true }); moved = true; } catch { }
                }
                if (!moved && fallSmi != null && s_mFallTeleportInWorld != null)
                {
                    try { s_mFallTeleportInWorld.Invoke(fallSmi, new object[] { targetCell }); moved = true; } catch { }
                }
                if (!moved && s_pCompTransform != null && s_mTransformExtSetPos != null && s_mGridCellToPosCBC != null && s_sceneLayerMove != null)
                {
                    try
                    {
                        object tr = s_pCompTransform.GetValue(mi, null);
                        object pos = s_mGridCellToPosCBC.Invoke(null, new object[] { targetCell, s_sceneLayerMove });
                        if (IsUnityAlive(tr) && pos != null)
                        {
                            s_mTransformExtSetPos.Invoke(null, new object[] { tr, pos });
                            if (IsUnityAlive(nav) && s_mNavSetCurrentNavType != null && s_navTypeFloor != null)
                            {
                                try { s_mNavSetCurrentNavType.Invoke(nav, new object[] { s_navTypeFloor }); } catch { }
                            }
                            moved = true;
                        }
                    }
                    catch { }
                }

                if (moved && IsUnityAlive(nav) && s_mNavUpdateProbe != null)
                {
                    try { s_mNavUpdateProbe.Invoke(nav, new object[] { true }); } catch { }
                }
                return moved;
            }
            catch { return false; }
        }

        static void SpawnRescuePopFx(int cell, string text)
        {
            if (string.IsNullOrEmpty(text) || !IsValidGameCell(cell) || s_tPopFX == null || s_mPopSpawnFx == null) return;
            try
            {
                object inst = s_fPopInst != null ? s_fPopInst.GetValue(null) : null;
                if (inst == null) return;
                if (s_fPopReady != null && !(bool)s_fPopReady.GetValue(inst)) return;
                if (s_fGridW == null || s_cVec3F3 == null) return;
                int gw = (int)s_fGridW.GetValue(null);
                if (gw <= 0) return;
                object sprite = s_fPopSpritePlus != null ? s_fPopSpritePlus.GetValue(inst) : null;
                object offset = s_cVec3F3.Invoke(new object[] { (cell % gw) + 0.5f, (cell / gw) + 0.5f, 0f });
                s_mPopSpawnFx.Invoke(inst, new object[] { sprite, text, null, offset, 2.2f, false, true });
            }
            catch { }
        }

        static void TickDuplicantProtection(int mask, bool manualForce, out int rescuedCount, out string lastSummary)
        {
            rescuedCount = 0;
            lastSummary = "";
            if ((mask & PROT_RESCUE_ALL) == 0) return;
            EnsureProtectionReflection();
            TrackProtectionSaveTransition();
            s_protSaveReadyTicks++;
            RefreshWorldAnchorsIfNeeded(manualForce);

            IList minions = GetLiveMinions();
            if (minions == null || minions.Count == 0) return;

            double nowSec = (System.DateTime.UtcNow - new System.DateTime(1970, 1, 1, 0, 0, 0, System.DateTimeKind.Utc)).TotalSeconds;

            // Pre-check unreachable counts per world when warming up to avoid mass false teleports on load
            Dictionary<int, int> worldAlive = new Dictionary<int, int>();
            Dictionary<int, int> worldUnreachable = new Dictionary<int, int>();
            if ((mask & PROT_ANTI_TRAPPED) != 0 && !manualForce && s_protSaveReadyTicks >= 10 && s_protSaveReadyTicks < 30 && s_mNavCanReachCell != null)
            {
                for (int i = 0; i < minions.Count; i++)
                {
                    object mi = minions[i];
                    if (!IsUnityAlive(mi)) continue;
                    object kpid = GetUnityComponent(mi, s_tKPrefabId);
                    if (HasMinionTag(kpid, s_tagDead) || HasMinionTag(kpid, s_tagStored) || HasMinionTag(kpid, s_tagStoredPrivate)
                        || HasMinionTag(kpid, s_tagInTransitTube) || HasMinionTag(kpid, s_tagMinionSelectPreview)) continue;
                    int fc = GetMinionCell(mi);
                    int wid = GetMinionWorldId(mi, fc);
                    if (wid < 0 || wid == 255 || IsWorldModuleInterior(wid)) continue;
                    List<int> ancs;
                    if (!s_worldAnchorsCache.TryGetValue(wid, out ancs) || ancs.Count == 0) continue;
                    int cntA; worldAlive.TryGetValue(wid, out cntA); worldAlive[wid] = cntA + 1;
                    object nav = s_tNavigator != null ? GetUnityComponent(mi, s_tNavigator) : null;
                    bool reach = false;
                    if (IsUnityAlive(nav))
                    {
                        for (int a = 0; a < ancs.Count; a++)
                        {
                            try { if ((bool)s_mNavCanReachCell.Invoke(nav, new object[] { ancs[a] })) { reach = true; break; } } catch { }
                        }
                    }
                    if (!reach) { int cntU; worldUnreachable.TryGetValue(wid, out cntU); worldUnreachable[wid] = cntU + 1; }
                }
            }

            for (int i = 0; i < minions.Count; i++)
            {
                try
                {
                    object mi = minions[i];
                    if (!IsUnityAlive(mi)) continue;
                    object kpid = GetUnityComponent(mi, s_tKPrefabId);
                    if (HasMinionTag(kpid, s_tagDead) || HasMinionTag(kpid, s_tagStored) || HasMinionTag(kpid, s_tagStoredPrivate)
                        || HasMinionTag(kpid, s_tagInTransitTube) || HasMinionTag(kpid, s_tagMinionSelectPreview))
                        continue;

                    int footCell = GetMinionCell(mi);
                    if (!IsValidGameCell(footCell)) continue;
                    int worldId = GetMinionWorldId(mi, footCell);
                    if (worldId < 0 || worldId == 255) continue;

                    int id = GetUnityInstanceId(mi);
                    if (id == 0) continue;
                    int headCell = CellAboveSafe(footCell);

                    if (IsCellSafeForDupe(footCell, worldId, false, true))
                        RecordDupeSafeCell(id, footCell);

                    object modComp = s_tModifiers != null ? GetUnityComponent(mi, s_tModifiers) : null;
                    object amounts = (modComp != null && s_fModAmounts != null) ? s_fModAmounts.GetValue(modComp) : null;
                    object fallSmi = GetMinionSmi(mi, s_tFallSmi);
                    object suffSmi = GetMinionSmi(mi, s_tSuffSmi);
                    object scaldSmi = GetMinionSmi(mi, s_tScaldSmi);
                    object health = s_tHealth != null ? GetUnityComponent(mi, s_tHealth) : null;
                    object suitEq = s_tSuitEquipper != null ? GetUnityComponent(mi, s_tSuitEquipper) : null;
                    bool wearingSuit = IsUnityAlive(suitEq) && InvokeBoolSafe(s_mSuitIsWearingAirtight, suitEq, false);

                    bool isIncap = (IsUnityAlive(health) && InvokeBoolSafe(s_mHealthIsIncap, health, false))
                        || HasMinionTag(kpid, s_tagIncapacitated);
                    if (IsUnityAlive(health) && InvokeBoolSafe(s_mHealthIsDefeated, health, false))
                        continue;

                    // Pre-compute entomb status (needed for emergency cooldown override)
                    bool footSolid = IsSolidCellSafe(footCell);
                    bool headSolid = IsValidGameCell(headCell) && IsSolidCellSafe(headCell);
                    bool tagEntomb = HasMinionTag(kpid, s_tagEntombed) || IsFallMonitorEntombed(fallSmi);
                    bool inDoor = ReadGridBool(s_fGridHasDoor, s_mGridHasDoorItem, footCell)
                        || (IsValidGameCell(headCell) && ReadGridBool(s_fGridHasDoor, s_mGridHasDoorItem, headCell));

                    bool entombTrigger = false;
                    if ((mask & PROT_ANTI_ENTOMB) != 0 && (footSolid || headSolid || tagEntomb))
                    {
                        if (inDoor && !tagEntomb && !manualForce)
                        {
                            int dt; s_dupeEntombDoorTicks.TryGetValue(id, out dt);
                            dt++;
                            s_dupeEntombDoorTicks[id] = dt;
                            if (dt >= 2) entombTrigger = true;
                        }
                        else
                        {
                            entombTrigger = true;
                        }
                    }
                    else
                    {
                        s_dupeEntombDoorTicks.Remove(id);
                    }

                    double cdUntil = 0;
                    s_dupeRescueCooldown.TryGetValue(id, out cdUntil);
                    if (!manualForce && nowSec < cdUntil)
                    {
                        bool allowEmergency = (entombTrigger || ((mask & PROT_ANTI_HAZARD) != 0 && isIncap)) && (cdUntil - nowSec <= 1.5);
                        if (!allowEmergency) continue;
                    }

                    string dModel;
                    string dName = GetDupeNameAndModel(mi, out dModel);
                    if (string.IsNullOrEmpty(dName)) dName = "#" + id.ToString(CultureInfo.InvariantCulture);

                    float breathPct = 1f;
                    TryGetAmountPct(amounts, "Breath", out breathPct);
                    float hpPct = 1f;
                    if (!TryGetAmountPct(amounts, "HitPoints", out hpPct) && IsUnityAlive(health) && s_pHealthHitPoints != null && s_pHealthMaxHitPoints != null)
                    {
                        try
                        {
                            float hp = Convert.ToSingle(s_pHealthHitPoints.GetValue(health, null), CultureInfo.InvariantCulture);
                            float mhp = Convert.ToSingle(s_pHealthMaxHitPoints.GetValue(health, null), CultureInfo.InvariantCulture);
                            if (mhp > 0.01f) hpPct = hp / mhp;
                        }
                        catch { }
                    }
                    float calPct = 1f;
                    TryGetAmountPct(amounts, "Calories", out calPct);

                    // Priority 1: Anti-Entombment (防活埋脱困)
                    if (entombTrigger)
                    {
                        int tgt = FindSafeRescueCell(id, footCell, worldId, fallSmi, 8, 12, false, false);
                        if (tgt >= 0 && RescueMoveDupeToCell(mi, fallSmi, tgt, true))
                        {
                            s_dupeEntombDoorTicks.Remove(id);
                            if (breathPct < 0.45f) SetAmountAtLeastPct(amounts, "Breath", 0.50f);
                            s_dupeRescueCooldown[id] = nowSec + 2.5;
                            s_rescueTotal++;
                            rescuedCount++;
                            lastSummary = dName + " · 防活埋脱困";
                            s_rescueLastMsg = lastSummary;
                            SpawnRescuePopFx(tgt, "防活埋脱困");
                            continue;
                        }
                    }

                    // Priority 2: Anti-Drowning / Suffocation (防淹死 / 防窒息)
                    if ((mask & PROT_ANTI_DROWN) != 0)
                    {
                        bool canBreath = suffSmi == null || InvokeBoolSafe(s_mSuffCanBreath, suffSmi, true);
                        bool isSuff = suffSmi != null && InvokeBoolSafe(s_mSuffIsSuffocating, suffSmi, false);
                        bool headLiquid = IsValidGameCell(headCell) && IsLiquidCellSafe(headCell);
                        bool suffIncap = HasMinionTag(kpid, s_tagSuffocatingIncap);

                        bool drownTrigger = suffIncap
                            || (breathPct <= 0.22f && (!canBreath || isSuff || headLiquid))
                            || (headLiquid && breathPct <= 0.38f && (!canBreath || isSuff || !wearingSuit));

                        bool isBionicO2Low = false;
                        if (s_tBionicO2Smi != null)
                        {
                            object o2Smi = GetMinionSmi(mi, s_tBionicO2Smi);
                            if (o2Smi != null)
                            {
                                try
                                {
                                    bool bEmpty = s_pBionicO2Empty != null && (bool)s_pBionicO2Empty.GetValue(o2Smi, null);
                                    float bPct = s_pBionicO2Pct != null ? Convert.ToSingle(s_pBionicO2Pct.GetValue(o2Smi, null), CultureInfo.InvariantCulture) : 1f;
                                    if (bPct <= 0.10f || (bEmpty && breathPct <= 0.30f)) isBionicO2Low = true;
                                }
                                catch { }
                            }
                        }

                        if (drownTrigger || isBionicO2Low)
                        {
                            int tgt = FindSafeRescueCell(id, footCell, worldId, fallSmi, 14, 14, true, false);
                            if (tgt >= 0 && RescueMoveDupeToCell(mi, fallSmi, tgt, false))
                            {
                                SetAmountAtLeastPct(amounts, "Breath", 0.60f);
                                if (isBionicO2Low) RefillBionicOxygenIfNeeded(mi, 0.45f);
                                if ((suffIncap || isIncap) && IsUnityAlive(health) && s_mHealthOnRecover != null)
                                {
                                    try { s_mHealthOnRecover.Invoke(health, null); } catch { }
                                }
                                string tagTxt = headLiquid ? "防淹死脱险" : "防窒息急救";
                                s_dupeRescueCooldown[id] = nowSec + 4.0;
                                s_rescueTotal++;
                                rescuedCount++;
                                lastSummary = dName + " · " + tagTxt;
                                s_rescueLastMsg = lastSummary;
                                SpawnRescuePopFx(tgt, tagTxt);
                                continue;
                            }
                        }
                    }

                    // Priority 3: Anti-Hazard / Low-HP / Incapacitation (防烫冻 / 残血免死兜底)
                    if ((mask & PROT_ANTI_HAZARD) != 0)
                    {
                        bool isScalding = scaldSmi != null && InvokeBoolSafe(s_mScaldIsScalding, scaldSmi, false);
                        bool isScolding = scaldSmi != null && InvokeBoolSafe(s_mScaldIsScolding, scaldSmi, false);
                        float cellTemp = ReadGridTempSafe(footCell);
                        float bionicBatPct = 1f;
                        bool hasBionicBat = TryGetAmountPct(amounts, "BionicInternalBattery", out bionicBatPct);
                        bool hazardTemp = !wearingSuit && (cellTemp >= 348f || cellTemp <= 238f);
                        bool hazardTrigger = isIncap || hpPct <= 0.25f
                            || ((isScalding || isScolding) && hpPct <= 0.65f)
                            || (hazardTemp && hpPct <= 0.70f)
                            || (hasBionicBat && bionicBatPct <= 0.05f && (hazardTemp || isScalding || isScolding || IsLiquidCellSafe(headCell)));

                        if (hazardTrigger)
                        {
                            int tgt = FindSafeRescueCell(id, footCell, worldId, fallSmi, 16, 14, false, true);
                            if (tgt >= 0 && RescueMoveDupeToCell(mi, fallSmi, tgt, true))
                            {
                                if (scaldSmi != null && s_mScaldResetAvg != null)
                                {
                                    try { s_mScaldResetAvg.Invoke(scaldSmi, null); } catch { }
                                }
                                if (hpPct < 0.65f) SetAmountAtLeastPct(amounts, "HitPoints", 0.75f);
                                if (isIncap && IsUnityAlive(health) && s_mHealthOnRecover != null)
                                {
                                    try { s_mHealthOnRecover.Invoke(health, null); } catch { }
                                }
                                if (calPct < 0.15f) SetAmountAtLeastPct(amounts, "Calories", 0.25f);
                                object radInst; float radVal, radMax;
                                if (TryReadAmount(amounts, "RadiationBalance", out radInst, out radVal, out radMax) && radVal > 100f && s_mAmtSetVal != null)
                                {
                                    try { s_mAmtSetVal.Invoke(radInst, new object[] { 0f }); } catch { }
                                }
                                if (hasBionicBat && bionicBatPct <= 0.10f)
                                    RefillBionicBatteryIfNeeded(mi, amounts, true);

                                s_dupeRescueCooldown[id] = nowSec + 4.0;
                                s_rescueTotal++;
                                rescuedCount++;
                                lastSummary = dName + " · 险境撤离保命";
                                s_rescueLastMsg = lastSummary;
                                SpawnRescuePopFx(tgt, "险境撤离保命");
                                continue;
                            }
                        }
                    }

                    // Priority 4: Anti-Trapped return to base anchor (防困死自动回城)
                    if ((mask & PROT_ANTI_TRAPPED) != 0 && (manualForce || s_protSaveReadyTicks >= 10)
                        && !IsWorldModuleInterior(worldId) && s_mNavCanReachCell != null)
                    {
                        List<int> anchors;
                        if (s_worldAnchorsCache.TryGetValue(worldId, out anchors) && anchors.Count > 0)
                        {
                            // Skip warmup false-positive if every dupe on this world looks unreachable
                            if (!manualForce && s_protSaveReadyTicks < 30)
                            {
                                int wa, wu;
                                if (worldAlive.TryGetValue(worldId, out wa) && worldUnreachable.TryGetValue(worldId, out wu) && wa > 0 && wu == wa)
                                    continue;
                            }

                            object nav = s_tNavigator != null ? GetUnityComponent(mi, s_tNavigator) : null;
                            if (IsUnityAlive(nav))
                            {
                                bool canReachAny = false;
                                for (int a = 0; a < anchors.Count; a++)
                                {
                                    try
                                    {
                                        if ((bool)s_mNavCanReachCell.Invoke(nav, new object[] { anchors[a] }))
                                        {
                                            canReachAny = true;
                                            break;
                                        }
                                    }
                                    catch { }
                                }

                                if (canReachAny)
                                {
                                    s_dupeTrappedTicks.Remove(id);
                                }
                                else
                                {
                                    int tt; s_dupeTrappedTicks.TryGetValue(id, out tt);
                                    tt++;
                                    s_dupeTrappedTicks[id] = tt;
                                    bool distressed = breathPct < 0.45f || calPct < 0.20f || hpPct < 0.60f;
                                    int threshold = distressed ? 5 : 18;
                                    if (manualForce || tt >= threshold)
                                    {
                                        int tgt = FindAnchorSafeCell(worldId, false, false);
                                        if (tgt >= 0 && RescueMoveDupeToCell(mi, fallSmi, tgt, true))
                                        {
                                            s_dupeTrappedTicks.Remove(id);
                                            s_dupeRescueCooldown[id] = nowSec + 15.0;
                                            s_rescueTotal++;
                                            rescuedCount++;
                                            lastSummary = dName + " · 被困自动回城";
                                            s_rescueLastMsg = lastSummary;
                                            SpawnRescuePopFx(tgt, "被困自动回城");
                                            continue;
                                        }
                                    }
                                }
                            }
                        }
                    }
                }
                catch { }
            }
        }

        static string CmdRescueNow()
        {
            int rescued;
            string last;
            TickDuplicantProtection(PROT_RESCUE_ALL, true, out rescued, out last);
            if (rescued > 0)
                return "OK rescued:" + rescued.ToString(CultureInfo.InvariantCulture) + "|" + SanitizeTsvField(last);
            return "OK rescued:0|";
        }

        static string CmdProtectStatus()
        {
            TrackProtectionSaveTransition();
            return "OK count:" + s_rescueTotal.ToString(CultureInfo.InvariantCulture) + "|last:" + SanitizeTsvField(s_rescueLastMsg);
        }

        public static void TickMainThread(int mask)
        {
            try
            {
                SyncSpeedControlFrame();
                if (!InitInSaveReflection()) return;
                if ((mask & 256) != 0) CmdPrintPod("0");
                if ((mask & 512) != 0) TickNoManualDelivery();
                if ((mask & 1024) != 0) TickEfficientSupply();

                int vitalsMask = mask & 31;
                int rescueMask = mask & PROT_RESCUE_ALL;
                if (vitalsMask == 0 && rescueMask == 0) return;

                if (vitalsMask != 0)
                {
                    EnsureProtectionReflection();
                    IList minions = GetLiveMinions();
                    if (minions != null)
                    {
                        for (int i = 0; i < minions.Count; i++)
                        {
                            object mi = minions[i];
                            if (mi == null) continue;
                            object modComp = s_mGetComponent.Invoke(mi, new object[] { s_tModifiers });
                            if (modComp == null) continue;
                            object amounts = s_fModAmounts.GetValue(modComp);
                            if (amounts == null) continue;

                            if ((vitalsMask & PROT_HUNGER_POWER) != 0)
                            {
                                SetAmountMaxOrZero(amounts, "Calories", true);
                                SetAmountMaxOrZero(amounts, "BionicInternalBattery", true);
                                SetAmountMaxOrZero(amounts, "BionicOil", true);
                                RefillBionicBatteryIfNeeded(mi, amounts, false);
                            }
                            if ((vitalsMask & PROT_STAMINA) != 0)
                            {
                                SetAmountMaxOrZero(amounts, "Stamina", true);
                            }
                            if ((vitalsMask & PROT_BLADDER_GUNK) != 0)
                            {
                                SetAmountMaxOrZero(amounts, "Bladder", false);
                                SetAmountMaxOrZero(amounts, "BionicGunk", false);
                            }
                            if ((vitalsMask & PROT_BREATH) != 0)
                            {
                                SetAmountMaxOrZero(amounts, "Breath", true);
                                SetAmountMaxOrZero(amounts, "BionicOxygenTank", true);
                                RefillBionicOxygenIfNeeded(mi, 0.60f);
                            }
                            if ((vitalsMask & PROT_HP_RAD) != 0)
                            {
                                SetAmountMaxOrZero(amounts, "ImmuneLevel", true);
                                SetAmountMaxOrZero(amounts, "HitPoints", true);
                                SetAmountMaxOrZero(amounts, "RadiationBalance", false);
                                if (s_tHealth != null && s_mHealthIsIncap != null && s_mHealthOnRecover != null)
                                {
                                    object health = GetUnityComponent(mi, s_tHealth);
                                    if (IsUnityAlive(health) && InvokeBoolSafe(s_mHealthIsIncap, health, false))
                                    {
                                        try { s_mHealthOnRecover.Invoke(health, null); } catch { }
                                    }
                                }
                            }
                        }
                    }
                }

                if (rescueMask != 0)
                {
                    int dummyCount;
                    string dummyLast;
                    TickDuplicantProtection(rescueMask, false, out dummyCount, out dummyLast);
                }
            }
            catch { }
        }

        public static string ExecMainThread(string cmd)
        {
            try
            {
                if (!InitInSaveReflection()) return "ERR init-insave";
                string raw = (cmd ?? "").Trim();
                if (raw.Length == 0) return "ERR empty-cmd";

                int sp = raw.IndexOf(' ');
                string verb = sp > 0 ? raw.Substring(0, sp) : raw;
                string arg = sp > 0 ? raw.Substring(sp + 1).Trim() : "";

                if (string.Equals(verb, "STUDYALL", StringComparison.OrdinalIgnoreCase))
                    return CmdStudyAll();
                if (string.Equals(verb, "GETWORKERDATA", StringComparison.OrdinalIgnoreCase))
                    return ExportWorkerDataCatalog(arg);
                if (string.Equals(verb, "GEYSERLIST", StringComparison.OrdinalIgnoreCase))
                    return CmdGeyserList();
                if (string.Equals(verb, "GEYSERCATALOG", StringComparison.OrdinalIgnoreCase))
                    return CmdGeyserCatalog();
                if (string.Equals(verb, "GEYSERSET", StringComparison.OrdinalIgnoreCase))
                    return CmdGeyserSet(arg);
                if (string.Equals(verb, "GEYSERTYPE", StringComparison.OrdinalIgnoreCase))
                    return CmdGeyserType(arg);
                if (string.Equals(verb, "GEYSERFOCUS", StringComparison.OrdinalIgnoreCase))
                    return CmdGeyserFocus(arg);
                if (string.Equals(verb, "GEYSERTRACK", StringComparison.OrdinalIgnoreCase))
                    return CmdGeyserTrack(arg);
                if (string.Equals(verb, "WORKSPEED", StringComparison.OrdinalIgnoreCase))
                    return CmdWorkSpeed(arg);
                if (string.Equals(verb, "SURVIVAL_NOW", StringComparison.OrdinalIgnoreCase))
                {
                    TickMainThread(31);
                    return "OK survival_now";
                }
                if (string.Equals(verb, "RESCUE_NOW", StringComparison.OrdinalIgnoreCase))
                    return CmdRescueNow();
                if (string.Equals(verb, "PROTECT_STATUS", StringComparison.OrdinalIgnoreCase))
                    return CmdProtectStatus();
                if (string.Equals(verb, "PRINTPOD", StringComparison.OrdinalIgnoreCase))
                    return CmdPrintPod(arg);
                if (string.Equals(verb, "DUPELIST", StringComparison.OrdinalIgnoreCase))
                    return CmdDupeList();
                if (string.Equals(verb, "TRAITCATALOG", StringComparison.OrdinalIgnoreCase))
                    return CmdTraitCatalog();
                if (string.Equals(verb, "SKILLGROUPS", StringComparison.OrdinalIgnoreCase))
                    return CmdSkillGroups();
                if (string.Equals(verb, "TRAITRULES", StringComparison.OrdinalIgnoreCase))
                    return CmdTraitRules();
                if (string.Equals(verb, "IMMIGRANT_STATE", StringComparison.OrdinalIgnoreCase))
                    return CmdImmigrantState();
                if (string.Equals(verb, "IMMIGRANT_REROLL_PREVIEW", StringComparison.OrdinalIgnoreCase))
                    return CmdImmigrantRerollPreview(arg);
                if (string.Equals(verb, "IMMIGRANT_COMMIT", StringComparison.OrdinalIgnoreCase))
                    return CmdImmigrantCommit(arg);
                if (string.Equals(verb, "IMMIGRANT_DISCARD", StringComparison.OrdinalIgnoreCase))
                    return CmdImmigrantDiscard(arg);
                if (string.Equals(verb, "IMMIGRANT_RESHUFFLE_PKG", StringComparison.OrdinalIgnoreCase))
                    return CmdImmigrantReshufflePkg(arg);
                if (string.Equals(verb, "IMMIGRANT_APPLY_PROFILE", StringComparison.OrdinalIgnoreCase))
                    return CmdImmigrantApplyProfile(arg);
                if (string.Equals(verb, "DUPPROFILE_APPLY_LIVE", StringComparison.OrdinalIgnoreCase))
                    return CmdDupProfileApplyLive(arg);
                if (string.Equals(verb, "IMMIGRANT_CLEAR_STAGED", StringComparison.OrdinalIgnoreCase))
                    return CmdImmigrantClearStaged();
                if (string.Equals(verb, "SETATTR", StringComparison.OrdinalIgnoreCase))
                    return CmdSetAttr(arg);
                if (string.Equals(verb, "SETAPTITUDES", StringComparison.OrdinalIgnoreCase))
                    return CmdSetAptitudes(arg);
                if (string.Equals(verb, "ADDTRAIT", StringComparison.OrdinalIgnoreCase))
                    return CmdAddTrait(arg);
                if (string.Equals(verb, "REMOVETRAIT", StringComparison.OrdinalIgnoreCase))
                    return CmdRemoveTrait(arg);
                if (string.Equals(verb, "CELLTEMP", StringComparison.OrdinalIgnoreCase))
                    return CmdCellTemp(arg);
                if (string.Equals(verb, "CELLVAC", StringComparison.OrdinalIgnoreCase))
                    return CmdCellVac(arg);
                if (string.Equals(verb, "CELLSPAWN", StringComparison.OrdinalIgnoreCase))
                    return CmdCellSpawn(arg);
                if (string.Equals(verb, "CELLSPAWNCURSOR", StringComparison.OrdinalIgnoreCase))
                    return CmdCellSpawnCursor(arg);
                if (string.Equals(verb, "CELLSOLID", StringComparison.OrdinalIgnoreCase))
                    return CmdCellSolid(arg);
                if (string.Equals(verb, "SPAWNCATALOG", StringComparison.OrdinalIgnoreCase))
                    return CmdSpawnCatalog(arg);
                if (string.Equals(verb, "ELEMCATALOG", StringComparison.OrdinalIgnoreCase))
                    return CmdElemCatalog();
                if (string.Equals(verb, "MODLIST", StringComparison.OrdinalIgnoreCase))
                    return CmdModList();
                if (string.Equals(verb, "MODTOGGLE", StringComparison.OrdinalIgnoreCase))
                    return CmdModToggle(arg);
                if (string.Equals(verb, "MODENABLEALL", StringComparison.OrdinalIgnoreCase))
                    return CmdModEnableAll(arg);
                if (string.Equals(verb, "MODMOVE", StringComparison.OrdinalIgnoreCase))
                    return CmdModMove(arg);
                if (string.Equals(verb, "MODUPDATE", StringComparison.OrdinalIgnoreCase))
                    return CmdModUpdate(arg);
                if (string.Equals(verb, "MODPRESET_APPLY", StringComparison.OrdinalIgnoreCase))
                    return CmdModPresetApply(arg);
                if (string.Equals(verb, "DLCLIST", StringComparison.OrdinalIgnoreCase))
                    return CmdDlcList();
                if (string.Equals(verb, "DLCSET", StringComparison.OrdinalIgnoreCase))
                    return CmdDlcSet(arg);
                if (string.Equals(verb, "DLCRESTART", StringComparison.OrdinalIgnoreCase))
                    return CmdDlcRestart();
                if (string.Equals(verb, "SPAWNENTITY", StringComparison.OrdinalIgnoreCase))
                    return CmdSpawnEntity(arg);
                if (string.Equals(verb, "SPAWNUNDO", StringComparison.OrdinalIgnoreCase))
                    return CmdSpawnUndo();
                if (string.Equals(verb, "SPAWNUNDOSTATE", StringComparison.OrdinalIgnoreCase))
                    return CmdSpawnUndoState();
                if (string.Equals(verb, "SPAWNDIAG", StringComparison.OrdinalIgnoreCase))
                    return CmdSpawnDiag(arg);
                if (string.Equals(verb, "SKILLADD", StringComparison.OrdinalIgnoreCase))
                    return CmdSkillAdd();
                if (string.Equals(verb, "SKILLALL", StringComparison.OrdinalIgnoreCase))
                    return CmdSkillAll();
                if (string.Equals(verb, "DUPESKILLLIST", StringComparison.OrdinalIgnoreCase))
                    return CmdDupeSkillList();
                if (string.Equals(verb, "DUPESKILLADD", StringComparison.OrdinalIgnoreCase))
                    return CmdDupeSkillAdd(arg);
                if (string.Equals(verb, "MORALEALL", StringComparison.OrdinalIgnoreCase))
                    return CmdMoraleAll(arg);
                if (string.Equals(verb, "CONDUITVAC", StringComparison.OrdinalIgnoreCase))
                    return CmdConduitVac(arg);
                if (string.Equals(verb, "CELLUNDO", StringComparison.OrdinalIgnoreCase))
                    return CmdCellUndo();
                if (string.Equals(verb, "UNDOSTATUS", StringComparison.OrdinalIgnoreCase))
                {
                    int uc = GetUndoCount();
                    string uLbl = uc > 0 ? (s_undoStack[uc - 1].Label ?? "") : "";
                    return "OK count:" + uc.ToString(CultureInfo.InvariantCulture) + "|" + uLbl;
                }
                if (string.Equals(verb, "UNDOCLEAR", StringComparison.OrdinalIgnoreCase))
                {
                    s_undoStack.Clear();
                    return "OK count:0|";
                }
                if (string.Equals(verb, "DIAG", StringComparison.OrdinalIgnoreCase))
                    return CmdDiagnostics();
                if (string.Equals(verb, "MERGEDEBRIS", StringComparison.OrdinalIgnoreCase))
                    return CmdMergeDebris(arg);
                if (string.Equals(verb, "FOCUSCELL", StringComparison.OrdinalIgnoreCase))
                    return CmdFocusCell(arg);
                if (string.Equals(verb, "FOCUSXY", StringComparison.OrdinalIgnoreCase))
                    return CmdFocusXY(arg);
                if (string.Equals(verb, "ACHIEVEMENTSTATE", StringComparison.OrdinalIgnoreCase))
                    return CmdAchievementState();
                if (string.Equals(verb, "POPFX", StringComparison.OrdinalIgnoreCase))
                    return CmdPopFx(arg);
                if (string.Equals(verb, "SAVEPATH", StringComparison.OrdinalIgnoreCase))
                    return CmdSavePath();
                if (string.Equals(verb, "SAVEINFO", StringComparison.OrdinalIgnoreCase))
                    return CmdSaveInfo();
                if (string.Equals(verb, "LOGISTICS_BUILDINGS", StringComparison.OrdinalIgnoreCase))
                    return CmdLogisticsBuildings();
                if (string.Equals(verb, "NOMANUAL_SET", StringComparison.OrdinalIgnoreCase))
                    return CmdNoManualSet(arg);
                if (string.Equals(verb, "NOMANUAL_STATUS", StringComparison.OrdinalIgnoreCase))
                    return CmdNoManualStatus();
                if (string.Equals(verb, "NOMANUAL_CLEARLOG", StringComparison.OrdinalIgnoreCase))
                {
                    s_noManualEvents.Clear();
                    return "OK cleared";
                }
                if (string.Equals(verb, "EFFSUPPLY_SET", StringComparison.OrdinalIgnoreCase))
                    return CmdEffSupplySet(arg);
                if (string.Equals(verb, "EFFSUPPLY_STATUS", StringComparison.OrdinalIgnoreCase))
                    return CmdEffSupplyStatus();
                if (string.Equals(verb, "EFFSUPPLY_CLEARLOG", StringComparison.OrdinalIgnoreCase))
                {
                    s_effEvents.Clear();
                    return "OK cleared";
                }
                if (string.Equals(verb, "EFFSUPPLY_REFILLONE", StringComparison.OrdinalIgnoreCase))
                    return CmdEffSupplyRefillOne(arg);
                if (string.Equals(verb, "LOGISTICS_RESET", StringComparison.OrdinalIgnoreCase))
                {
                    RestoreNoManualDelivery();
                    RestoreEfficientSupply();
                    s_noManualEnabled = false;
                    s_effSupplyEnabled = false;
                    return "OK logistics_reset";
                }
                if (string.Equals(verb, "INFOCARD", StringComparison.OrdinalIgnoreCase))
                    return CmdInfoCard();
                if (string.Equals(verb, "SPEEDCTL", StringComparison.OrdinalIgnoreCase))
                    return CmdSpeedCtl(arg);
                if (string.Equals(verb, "COLONYINFO", StringComparison.OrdinalIgnoreCase))
                    return CmdColonyInfo();
                if (string.Equals(verb, "GASSNAP", StringComparison.OrdinalIgnoreCase))
                    return CmdGasSnap(arg);
                if (string.Equals(verb, "MAPSNAP", StringComparison.OrdinalIgnoreCase))
                    return CmdMapSnap(arg);
                if (string.Equals(verb, "AUTOSNAP", StringComparison.OrdinalIgnoreCase))
                    return CmdAutoSnap(arg);
                if (string.Equals(verb, "DISPLAYMODE", StringComparison.OrdinalIgnoreCase))
                    return CmdDisplayMode(arg);
                if (string.Equals(verb, "CLEAR_NOTIFICATIONS", StringComparison.OrdinalIgnoreCase))
                    return CmdClearDismissibleNotifications();
                if (string.Equals(verb, "TECHGRAPH", StringComparison.OrdinalIgnoreCase))
                    return CmdTechGraph(arg);
                if (string.Equals(verb, "TECHICONS", StringComparison.OrdinalIgnoreCase))
                    return CmdTechIcons(arg);
                if (string.Equals(verb, "RESEARCHPLAN_STEP", StringComparison.OrdinalIgnoreCase))
                    return CmdResearchPlanStep(arg);
                if (string.Equals(verb, "RESEARCHCANCEL", StringComparison.OrdinalIgnoreCase))
                    return CmdResearchCancel();
                if (string.Equals(verb, "CLEANUP", StringComparison.OrdinalIgnoreCase))
                {
                    s_undoStack.Clear();
                    s_stagedImmigrants.Clear();
                    s_autoAppliedBatches.Clear();
                    s_stagedScreenHash = 0;
                    s_wasImmigrantScreenOpen = false;
                    if (s_customSlotsEnabled)
                        ApplyCustomSpeedSlots(GetSpeedControlInstance(), false, 0f, 1f, 2f, 3f);
                    RestoreTrainerSpeedOverride(GetSpeedControlInstance());
                    RestoreNoManualDelivery();
                    RestoreEfficientSupply();
                    s_noManualEnabled = false;
                    s_effSupplyEnabled = false;
                    ResetProtectionState();
                    return CmdWorkSpeed("0");
                }

                return "ERR unknown-cmd:" + verb;
            }
            catch (Exception e)
            {
                Exception inner = e;
                while (inner.InnerException != null) inner = inner.InnerException;
                return "ERR exc:" + inner.Message;
            }
        }

        // ==================== 研究计划与互动科技树（TECHGRAPH / RESEARCHPLAN_STEP / RESEARCHCANCEL） ====================

        static string SanitizeTsvField(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            StringBuilder sb = new StringBuilder(s.Length);
            bool inTag = false;
            for (int i = 0; i < s.Length; i++)
            {
                char ch = s[i];
                if (ch == '<') { inTag = true; continue; }
                if (ch == '>') { inTag = false; continue; }
                if (inTag) continue;
                if (ch == '\t' || ch == '\r' || ch == '\n') sb.Append(' ');
                else if (ch == '|') sb.Append('/');
                else sb.Append(ch);
            }
            return sb.ToString().Trim();
        }

        static string ReadMemberStr(object obj, string name)
        {
            if (obj == null) return "";
            Type t = obj.GetType();
            try
            {
                FieldInfo f = FindFieldChain(t, name);
                if (f != null) { object v = f.GetValue(obj); return v != null ? v.ToString() : ""; }
                PropertyInfo p = t.GetProperty(name, ALL);
                if (p != null) { object v = p.GetValue(obj, null); return v != null ? v.ToString() : ""; }
            }
            catch { }
            return "";
        }

        static float ReadMemberFloat(object obj, string name, float defVal)
        {
            if (obj == null) return defVal;
            Type t = obj.GetType();
            try
            {
                FieldInfo f = FindFieldChain(t, name);
                if (f != null) return Convert.ToSingle(f.GetValue(obj), CultureInfo.InvariantCulture);
                PropertyInfo p = t.GetProperty(name, ALL);
                if (p != null) return Convert.ToSingle(p.GetValue(obj, null), CultureInfo.InvariantCulture);
            }
            catch { }
            return defVal;
        }

        static object ReadMemberObj(object obj, string name)
        {
            if (obj == null) return null;
            Type t = obj.GetType();
            try
            {
                FieldInfo f = FindFieldChain(t, name);
                if (f != null) return f.GetValue(obj);
                PropertyInfo p = t.GetProperty(name, ALL);
                if (p != null) return p.GetValue(obj, null);
            }
            catch { }
            return null;
        }

        static string FormatDictKv(object dictObj)
        {
            IDictionary dict = dictObj as IDictionary;
            if (dict == null || dict.Count == 0) return "";
            StringBuilder sb = new StringBuilder();
            foreach (DictionaryEntry de in dict)
            {
                if (de.Key == null || de.Value == null) continue;
                float val;
                try { val = Convert.ToSingle(de.Value, CultureInfo.InvariantCulture); }
                catch { continue; }
                if (val <= 0f) continue;
                if (sb.Length > 0) sb.Append(',');
                sb.Append(de.Key.ToString().Replace(',', '_').Replace(':', '_')).Append(':')
                  .Append(val.ToString("0.#", CultureInfo.InvariantCulture));
            }
            return sb.ToString();
        }

        static string CmdTechGraph(string arg)
        {
            object db = s_mDbGet != null ? s_mDbGet.Invoke(null, null) : null;
            if (db == null)
            {
                Type tDb = s_asmCs != null ? s_asmCs.GetType("Db", false) : null;
                MethodInfo mGet = tDb != null ? tDb.GetMethod("Get", ALL, null, Type.EmptyTypes, null) : null;
                if (mGet != null) db = mGet.Invoke(null, null);
            }
            if (db == null) return "ERR no-db";

            Type tDlc = s_tDlcManager ?? (s_asmFp != null ? s_asmFp.GetType("DlcManager", false) : null)
                        ?? (s_asmCs != null ? s_asmCs.GetType("DlcManager", false) : null);
            bool isExp1 = false;
            string activeDlcs = "";
            MethodInfo mIsDlcValid = null;
            if (tDlc != null)
            {
                try
                {
                    MethodInfo mExp1 = tDlc.GetMethod("IsExpansion1Active", ALL, null, Type.EmptyTypes, null);
                    if (mExp1 != null) isExp1 = (bool)mExp1.Invoke(null, null);
                }
                catch { }
                try
                {
                    MethodInfo mActive = tDlc.GetMethod("GetActiveDLCIds", ALL, null, Type.EmptyTypes, null);
                    string[] dlcs = mActive != null ? (mActive.Invoke(null, null) as string[]) : null;
                    if (dlcs != null && dlcs.Length > 0) activeDlcs = string.Join(",", dlcs);
                }
                catch { }
                try
                {
                    mIsDlcValid = tDlc.GetMethod("IsDlcListValidForCurrentContent", ALL, null, new Type[] { typeof(string[]) }, null);
                }
                catch { }
            }

            Type tResearch = s_asmCs != null ? s_asmCs.GetType("Research", false) : null;
            object research = null;
            MethodInfo mGetOrAdd = null;
            string activeId = "";
            string targetId = "";
            if (tResearch != null)
            {
                FieldInfo fInst = tResearch.GetField("Instance", ALL);
                if (fInst != null) research = fInst.GetValue(null);
                Type tTech = s_asmCs != null ? s_asmCs.GetType("Tech", false) : null;
                if (tTech != null)
                    mGetOrAdd = tResearch.GetMethod("GetOrAdd", ALL, null, new Type[] { tTech }, null);
                if (research != null)
                {
                    try
                    {
                        MethodInfo mAct = tResearch.GetMethod("GetActiveResearch", ALL, null, Type.EmptyTypes, null);
                        object actTi = mAct != null ? mAct.Invoke(research, null) : null;
                        object actTech = ReadMemberObj(actTi, "tech");
                        activeId = ReadMemberStr(actTech, "Id");
                    }
                    catch { }
                    try
                    {
                        MethodInfo mTgt = tResearch.GetMethod("GetTargetResearch", ALL, null, Type.EmptyTypes, null);
                        object tgtTi = mTgt != null ? mTgt.Invoke(research, null) : null;
                        object tgtTech = ReadMemberObj(tgtTi, "tech");
                        targetId = ReadMemberStr(tgtTech, "Id");
                    }
                    catch { }
                }
            }

            StringBuilder sb = new StringBuilder(16384);
            sb.Append("META\tdlc=").Append(isExp1 ? "exp1" : "base")
              .Append("\tdlcs=").Append(SanitizeTsvField(activeDlcs))
              .Append("\tactive=").Append(SanitizeTsvField(activeId))
              .Append("\ttarget=").Append(SanitizeTsvField(targetId))
              .Append('\n');

            IList rtypes = GetResearchTypeList(research);
            if (rtypes != null)
            {
                for (int i = 0; i < rtypes.Count; i++)
                {
                    object rt = rtypes[i];
                    if (rt == null) continue;
                    string rid = SanitizeTsvField(ReadMemberStr(rt, "id"));
                    if (string.IsNullOrEmpty(rid)) continue;
                    string rname = SanitizeTsvField(ReadMemberStr(rt, "name"));
                    object colObj = ReadMemberObj(rt, "color");
                    string hex = ColorObjToHex(colObj, "8FA4E6");
                    sb.Append("RTYPE\t").Append(rid).Append('\t').Append(rname).Append('\t').Append(hex).Append('\n');
                }
            }

            object titlesRes = ReadMemberObj(db, "TechTreeTitles");
            IList titles = ReadMemberObj(titlesRes, "resources") as IList;
            if (titles != null)
            {
                for (int i = 0; i < titles.Count; i++)
                {
                    object cat = titles[i];
                    if (cat == null) continue;
                    string cid = SanitizeTsvField(ReadMemberStr(cat, "Id"));
                    if (string.IsNullOrEmpty(cid)) continue;
                    string cname = SanitizeTsvField(ReadMemberStr(cat, "Name"));
                    object node = ReadMemberObj(cat, "node");
                    float nx = ReadMemberFloat(node, "nodeX", 0f);
                    float ny = ReadMemberFloat(node, "nodeY", 0f);
                    float nw = ReadMemberFloat(node, "width", 180f);
                    float nh = ReadMemberFloat(node, "height", 200f);
                    sb.Append("CAT\t").Append(cid).Append('\t').Append(cname).Append('\t')
                      .Append(nx.ToString("0.#", CultureInfo.InvariantCulture)).Append('\t')
                      .Append(ny.ToString("0.#", CultureInfo.InvariantCulture)).Append('\t')
                      .Append(nw.ToString("0.#", CultureInfo.InvariantCulture)).Append('\t')
                      .Append(nh.ToString("0.#", CultureInfo.InvariantCulture)).Append('\n');
                }
            }

            object techsRes = ReadMemberObj(db, "Techs");
            IList techs = ReadMemberObj(techsRes, "resources") as IList;
            if (techs == null || techs.Count == 0) return "ERR no-techs";

            int count = 0;
            for (int i = 0; i < techs.Count; i++)
            {
                object tech = techs[i];
                if (tech == null) continue;
                string tid = SanitizeTsvField(ReadMemberStr(tech, "Id"));
                if (string.IsNullOrEmpty(tid)) continue;
                string tname = SanitizeTsvField(ReadMemberStr(tech, "Name"));
                string tcat = SanitizeTsvField(ReadMemberStr(tech, "category"));
                int tier = (int)ReadMemberFloat(tech, "tier", 0f);
                object node = ReadMemberObj(tech, "node");
                float nx = ReadMemberFloat(node, "nodeX", 0f);
                float ny = ReadMemberFloat(node, "nodeY", 0f);
                float nw = ReadMemberFloat(node, "width", 172f);
                float nh = ReadMemberFloat(node, "height", 86f);

                bool complete = false;
                string progStr = "";
                if (research != null && mGetOrAdd != null)
                {
                    try
                    {
                        object ti = mGetOrAdd.Invoke(research, new object[] { tech });
                        if (ti != null)
                        {
                            MethodInfo mComp = ti.GetType().GetMethod("IsComplete", ALL, null, Type.EmptyTypes, null);
                            if (mComp != null) complete = (bool)mComp.Invoke(ti, null);
                            else
                            {
                                object cv = ReadMemberObj(ti, "complete");
                                if (cv is bool) complete = (bool)cv;
                            }
                            object inv = ReadMemberObj(ti, "progressInventory");
                            if (inv != null) progStr = FormatDictKv(ReadMemberObj(inv, "PointsByTypeID"));
                        }
                    }
                    catch { }
                }

                string reqCsv = "";
                IList reqs = ReadMemberObj(tech, "requiredTech") as IList;
                if (reqs != null && reqs.Count > 0)
                {
                    StringBuilder rsb = new StringBuilder();
                    for (int r = 0; r < reqs.Count; r++)
                    {
                        string rid = SanitizeTsvField(ReadMemberStr(reqs[r], "Id"));
                        if (string.IsNullOrEmpty(rid)) continue;
                        if (rsb.Length > 0) rsb.Append(',');
                        rsb.Append(rid);
                    }
                    reqCsv = rsb.ToString();
                }

                string costStr = FormatDictKv(ReadMemberObj(tech, "costsByResearchTypeID"));

                string itemsPipe = "";
                IList uItems = ReadMemberObj(tech, "unlockedItems") as IList;
                if (uItems != null && uItems.Count > 0)
                {
                    StringBuilder isb = new StringBuilder();
                    for (int u = 0; u < uItems.Count; u++)
                    {
                        object it = uItems[u];
                        if (it == null) continue;
                        if (mIsDlcValid != null)
                        {
                            try
                            {
                                string[] reqDlc = ReadMemberObj(it, "requiredDlcIds") as string[];
                                if (reqDlc != null && reqDlc.Length > 0)
                                {
                                    bool okReq = (bool)mIsDlcValid.Invoke(null, new object[] { reqDlc });
                                    if (!okReq) continue;
                                }
                                string[] fobDlc = ReadMemberObj(it, "forbiddenDlcIds") as string[];
                                if (fobDlc != null && fobDlc.Length > 0)
                                {
                                    bool anyForb = (bool)mIsDlcValid.Invoke(null, new object[] { fobDlc });
                                    if (anyForb) continue;
                                }
                            }
                            catch { }
                        }
                        string itemId = SanitizeTsvField(ReadMemberStr(it, "Id")).Replace("~", "");
                        string iname = SanitizeTsvField(ReadMemberStr(it, "Name")).Replace("~", "");
                        if (string.IsNullOrEmpty(iname)) iname = itemId;
                        if (string.IsNullOrEmpty(iname)) continue;
                        string dlcTag = ReadFirstDlcTag(it);
                        if (isb.Length > 0) isb.Append('|');
                        isb.Append(itemId).Append('~').Append(iname).Append('~').Append(dlcTag);
                    }
                    itemsPipe = isb.ToString();
                }

                bool isAct = string.Equals(tid, activeId, StringComparison.OrdinalIgnoreCase);
                bool isTgt = string.Equals(tid, targetId, StringComparison.OrdinalIgnoreCase);

                sb.Append("TECH\t").Append(tid).Append('\t').Append(tname).Append('\t').Append(tcat).Append('\t')
                  .Append(tier.ToString(CultureInfo.InvariantCulture)).Append('\t')
                  .Append(nx.ToString("0.#", CultureInfo.InvariantCulture)).Append('\t')
                  .Append(ny.ToString("0.#", CultureInfo.InvariantCulture)).Append('\t')
                  .Append(nw.ToString("0.#", CultureInfo.InvariantCulture)).Append('\t')
                  .Append(nh.ToString("0.#", CultureInfo.InvariantCulture)).Append('\t')
                  .Append(complete ? "1" : "0").Append('\t')
                  .Append(isAct ? "1" : "0").Append('\t')
                  .Append(isTgt ? "1" : "0").Append('\t')
                  .Append(reqCsv).Append('\t')
                  .Append(costStr).Append('\t')
                  .Append(progStr).Append('\t')
                  .Append(itemsPipe).Append('\n');
                count++;
            }

            string tsv = sb.ToString();
            string outPath = (arg ?? "").Trim();
            if (!string.IsNullOrEmpty(outPath))
            {
                string dir = Path.GetDirectoryName(outPath);
                if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir)) Directory.CreateDirectory(dir);
                File.WriteAllText(outPath, tsv, new UTF8Encoding(false));
                return "OK " + count.ToString(CultureInfo.InvariantCulture);
            }
            return "OK\n" + tsv;
        }

        static string SafeIconFileName(string id)
        {
            if (string.IsNullOrEmpty(id)) return "_";
            StringBuilder sb = new StringBuilder(id.Length);
            for (int i = 0; i < id.Length; i++)
            {
                char c = id[i];
                if ((c >= 'A' && c <= 'Z') || (c >= 'a' && c <= 'z') || (c >= '0' && c <= '9') || c == '_' || c == '-')
                    sb.Append(c);
                else
                    sb.Append('_');
            }
            return sb.ToString();
        }

        static string ReadFirstDlcTag(object item)
        {
            if (item == null) return "";
            try
            {
                string[] req = null;
                MethodInfo mReq = item.GetType().GetMethod("GetRequiredDlcIds", ALL, null, Type.EmptyTypes, null);
                if (mReq != null) req = mReq.Invoke(item, null) as string[];
                if (req == null) req = ReadMemberObj(item, "requiredDlcIds") as string[];
                if (req != null)
                {
                    for (int i = 0; i < req.Length; i++)
                    {
                        string d = (req[i] ?? "").Trim();
                        if (d.Length > 0 && !string.Equals(d, "VANILLA_ID", StringComparison.OrdinalIgnoreCase))
                            return SanitizeTsvField(d).Replace("~", "");
                    }
                }
            }
            catch { }
            return "";
        }

        static IList GetResearchTypeList(object research)
        {
            try
            {
                object rtContainer = research != null ? ReadMemberObj(research, "researchTypes") : null;
                if (rtContainer == null && s_asmCs != null)
                {
                    Type tRt = s_asmCs.GetType("ResearchTypes", false);
                    if (tRt != null) rtContainer = Activator.CreateInstance(tRt);
                }
                if (rtContainer != null)
                    return ReadMemberObj(rtContainer, "Types") as IList;
            }
            catch { }
            return null;
        }

        static string ColorObjToHex(object colObj, string fallbackHex)
        {
            if (colObj == null) return fallbackHex;
            try
            {
                float r = ReadMemberFloat(colObj, "r", -1f);
                float g = ReadMemberFloat(colObj, "g", -1f);
                float b = ReadMemberFloat(colObj, "b", -1f);
                if (r < 0f || g < 0f || b < 0f) return fallbackHex;
                int ri = Math.Max(0, Math.Min(255, (int)Math.Round(r * 255f)));
                int gi = Math.Max(0, Math.Min(255, (int)Math.Round(g * 255f)));
                int bi = Math.Max(0, Math.Min(255, (int)Math.Round(b * 255f)));
                return ri.ToString("X2", CultureInfo.InvariantCulture) +
                       gi.ToString("X2", CultureInfo.InvariantCulture) +
                       bi.ToString("X2", CultureInfo.InvariantCulture);
            }
            catch { return fallbackHex; }
        }

        static Dictionary<string, Type> s_unityTypeCache;

        static Type FindUnityType(string fullName)
        {
            if (s_unityTypeCache == null) s_unityTypeCache = new Dictionary<string, Type>(StringComparer.Ordinal);
            Type cached;
            if (s_unityTypeCache.TryGetValue(fullName, out cached)) return cached;
            Type found = null;
            try { if (s_asmCore != null) found = s_asmCore.GetType(fullName, false); } catch { }
            if (found == null)
            {
                try { if (s_asmMoonoEngine != null) found = s_asmMoonoEngine.GetType(fullName, false); } catch { }
            }
            if (found == null)
            {
                try
                {
                    Assembly[] asms = AppDomain.CurrentDomain.GetAssemblies();
                    for (int i = 0; i < asms.Length; i++)
                    {
                        try
                        {
                            Type t = asms[i].GetType(fullName, false);
                            if (t != null) { found = t; break; }
                        }
                        catch { }
                    }
                }
                catch { }
            }
            s_unityTypeCache[fullName] = found;
            return found;
        }

        sealed class IconExportCtx
        {
            public Type TTexture, TTexture2D, TRenderTexture, TRtFormat, TRtRw, TTexFormat;
            public Type TGraphics, TGL, TRect, TVec2, TColor, TColor32, TImgConv, TObj;
            public MethodInfo MBlit, MGetTemp5, MGetTemp3, MReleaseTemp, MReadPixels, MApply, MGetPixels32, MSetPixels32;
            public MethodInfo MEncodeStatic, MEncodeInst, MDestroyImm, MGlClear;
            public PropertyInfo PRtActive, PSpriteTex, PSpriteTexRect, PSpriteRect, PTexW, PTexH;
            public ConstructorInfo CTex2D, CRect, CVec2, CColor;
            public object ValArgb32, ValSRgb, ValRgba32, ValClearColor;
            public bool Ready;
        }

        static IconExportCtx BuildIconExportCtx()
        {
            IconExportCtx c = new IconExportCtx();
            c.TTexture = FindUnityType("UnityEngine.Texture");
            c.TTexture2D = FindUnityType("UnityEngine.Texture2D");
            c.TRenderTexture = FindUnityType("UnityEngine.RenderTexture");
            c.TRtFormat = FindUnityType("UnityEngine.RenderTextureFormat");
            c.TRtRw = FindUnityType("UnityEngine.RenderTextureReadWrite");
            c.TTexFormat = FindUnityType("UnityEngine.TextureFormat");
            c.TGraphics = FindUnityType("UnityEngine.Graphics");
            c.TGL = FindUnityType("UnityEngine.GL");
            c.TRect = FindUnityType("UnityEngine.Rect");
            c.TVec2 = FindUnityType("UnityEngine.Vector2");
            c.TColor = FindUnityType("UnityEngine.Color");
            c.TColor32 = FindUnityType("UnityEngine.Color32");
            c.TImgConv = FindUnityType("UnityEngine.ImageConversion");
            c.TObj = FindUnityType("UnityEngine.Object");
            Type tSprite = FindUnityType("UnityEngine.Sprite");

            if (c.TTexture == null || c.TTexture2D == null || c.TRenderTexture == null ||
                c.TGraphics == null || c.TRect == null || c.TVec2 == null || tSprite == null)
                return c;

            c.PRtActive = c.TRenderTexture.GetProperty("active", ALL);
            c.MReleaseTemp = c.TRenderTexture.GetMethod("ReleaseTemporary", ALL, null, new Type[] { c.TRenderTexture }, null);
            if (c.TRtFormat != null && c.TRtRw != null)
            {
                c.MGetTemp5 = c.TRenderTexture.GetMethod("GetTemporary", ALL, null,
                    new Type[] { typeof(int), typeof(int), typeof(int), c.TRtFormat, c.TRtRw }, null);
                try { c.ValArgb32 = Enum.Parse(c.TRtFormat, "ARGB32", true); } catch { }
                try { c.ValSRgb = Enum.Parse(c.TRtRw, "Default", true); } catch { }
                if (c.ValSRgb == null) { try { c.ValSRgb = Enum.Parse(c.TRtRw, "sRGB", true); } catch { } }
            }
            c.MGetTemp3 = c.TRenderTexture.GetMethod("GetTemporary", ALL, null,
                new Type[] { typeof(int), typeof(int), typeof(int) }, null);

            c.MBlit = c.TGraphics.GetMethod("Blit", ALL, null,
                new Type[] { c.TTexture, c.TRenderTexture, c.TVec2, c.TVec2 }, null);

            if (c.TTexFormat != null)
            {
                c.CTex2D = c.TTexture2D.GetConstructor(new Type[] { typeof(int), typeof(int), c.TTexFormat, typeof(bool) });
                try { c.ValRgba32 = Enum.Parse(c.TTexFormat, "RGBA32", true); } catch { }
            }
            c.MReadPixels = c.TTexture2D.GetMethod("ReadPixels", ALL, null, new Type[] { c.TRect, typeof(int), typeof(int) }, null);
            c.MApply = c.TTexture2D.GetMethod("Apply", ALL, null, Type.EmptyTypes, null);
            c.MGetPixels32 = c.TTexture2D.GetMethod("GetPixels32", ALL, null, Type.EmptyTypes, null);
            if (c.TColor32 != null)
                c.MSetPixels32 = c.TTexture2D.GetMethod("SetPixels32", ALL, null, new Type[] { c.TColor32.MakeArrayType() }, null);

            if (c.TImgConv != null)
                c.MEncodeStatic = c.TImgConv.GetMethod("EncodeToPNG", ALL, null, new Type[] { c.TTexture2D }, null);
            c.MEncodeInst = c.TTexture2D.GetMethod("EncodeToPNG", ALL, null, Type.EmptyTypes, null);

            if (c.TObj != null)
                c.MDestroyImm = c.TObj.GetMethod("DestroyImmediate", ALL, null, new Type[] { c.TObj }, null);

            c.CRect = c.TRect.GetConstructor(new Type[] { typeof(float), typeof(float), typeof(float), typeof(float) });
            c.CVec2 = c.TVec2.GetConstructor(new Type[] { typeof(float), typeof(float) });
            if (c.TColor != null)
            {
                c.CColor = c.TColor.GetConstructor(new Type[] { typeof(float), typeof(float), typeof(float), typeof(float) });
                if (c.CColor != null) c.ValClearColor = c.CColor.Invoke(new object[] { 0f, 0f, 0f, 0f });
                if (c.TGL != null)
                    c.MGlClear = c.TGL.GetMethod("Clear", ALL, null, new Type[] { typeof(bool), typeof(bool), c.TColor }, null);
            }

            c.PSpriteTex = tSprite.GetProperty("texture", ALL);
            c.PSpriteTexRect = tSprite.GetProperty("textureRect", ALL);
            c.PSpriteRect = tSprite.GetProperty("rect", ALL);
            c.PTexW = c.TTexture.GetProperty("width", ALL);
            c.PTexH = c.TTexture.GetProperty("height", ALL);

            c.Ready = c.PRtActive != null && c.MReleaseTemp != null && c.MBlit != null &&
                      (c.MGetTemp5 != null || c.MGetTemp3 != null) &&
                      c.CTex2D != null && c.ValRgba32 != null && c.MReadPixels != null &&
                      c.MApply != null && (c.MEncodeStatic != null || c.MEncodeInst != null) &&
                      c.CRect != null && c.CVec2 != null &&
                      c.PSpriteTex != null && (c.PSpriteTexRect != null || c.PSpriteRect != null) &&
                      c.PTexW != null && c.PTexH != null;
            return c;
        }

        static bool ExportSpriteToPng(IconExportCtx ctx, object spriteObj, object tintColorObj, string outPath)
        {
            if (ctx == null || !ctx.Ready || spriteObj == null) return false;
            object tex = null;
            try { tex = ctx.PSpriteTex.GetValue(spriteObj, null); } catch { }
            if (tex == null) return false;

            float tw = Convert.ToSingle(ctx.PTexW.GetValue(tex, null), CultureInfo.InvariantCulture);
            float th = Convert.ToSingle(ctx.PTexH.GetValue(tex, null), CultureInfo.InvariantCulture);
            if (tw < 1f || th < 1f) return false;

            object rectObj = null;
            try { if (ctx.PSpriteTexRect != null) rectObj = ctx.PSpriteTexRect.GetValue(spriteObj, null); } catch { }
            if (rectObj == null && ctx.PSpriteRect != null)
            {
                try { rectObj = ctx.PSpriteRect.GetValue(spriteObj, null); } catch { }
            }
            if (rectObj == null) return false;

            float rx = ReadMemberFloat(rectObj, "x", 0f);
            float ry = ReadMemberFloat(rectObj, "y", 0f);
            float rw = ReadMemberFloat(rectObj, "width", 0f);
            float rh = ReadMemberFloat(rectObj, "height", 0f);
            if (rw < 1f || rh < 1f) return false;

            float maxSide = Math.Max(rw, rh);
            float scale = 64f / maxSide;
            int dstW = Math.Max(8, Math.Min(64, (int)Math.Round(rw * scale)));
            int dstH = Math.Max(8, Math.Min(64, (int)Math.Round(rh * scale)));

            object prevRt = null;
            object rt = null;
            object readTex = null;
            try
            {
                prevRt = ctx.PRtActive.GetValue(null, null);
                if (ctx.MGetTemp5 != null && ctx.ValArgb32 != null && ctx.ValSRgb != null)
                    rt = ctx.MGetTemp5.Invoke(null, new object[] { dstW, dstH, 0, ctx.ValArgb32, ctx.ValSRgb });
                else
                    rt = ctx.MGetTemp3.Invoke(null, new object[] { dstW, dstH, 0 });
                if (rt == null) return false;

                ctx.PRtActive.SetValue(null, rt, null);
                if (ctx.MGlClear != null && ctx.ValClearColor != null)
                {
                    try { ctx.MGlClear.Invoke(null, new object[] { true, true, ctx.ValClearColor }); } catch { }
                }

                object uvScale = ctx.CVec2.Invoke(new object[] { rw / tw, rh / th });
                object uvOffset = ctx.CVec2.Invoke(new object[] { rx / tw, ry / th });
                ctx.MBlit.Invoke(null, new object[] { tex, rt, uvScale, uvOffset });

                readTex = ctx.CTex2D.Invoke(new object[] { dstW, dstH, ctx.ValRgba32, false });
                object readRect = ctx.CRect.Invoke(new object[] { 0f, 0f, (float)dstW, (float)dstH });
                ctx.MReadPixels.Invoke(readTex, new object[] { readRect, 0, 0 });
                ctx.MApply.Invoke(readTex, null);

                // Optional tint multiply when sprite is tinted (e.g. building UI color)
                if (tintColorObj != null && ctx.MGetPixels32 != null && ctx.MSetPixels32 != null)
                {
                    float tr = ReadMemberFloat(tintColorObj, "r", 1f);
                    float tg = ReadMemberFloat(tintColorObj, "g", 1f);
                    float tb = ReadMemberFloat(tintColorObj, "b", 1f);
                    if (tr < 0.99f || tg < 0.99f || tb < 0.99f)
                    {
                        Array px = ctx.MGetPixels32.Invoke(readTex, null) as Array;
                        if (px != null && px.Length > 0)
                        {
                            FieldInfo fR = ctx.TColor32.GetField("r", ALL);
                            FieldInfo fG = ctx.TColor32.GetField("g", ALL);
                            FieldInfo fB = ctx.TColor32.GetField("b", ALL);
                            if (fR != null && fG != null && fB != null)
                            {
                                for (int p = 0; p < px.Length; p++)
                                {
                                    object c32 = px.GetValue(p);
                                    byte nr = (byte)Math.Max(0, Math.Min(255, (int)Math.Round(Convert.ToByte(fR.GetValue(c32)) * tr)));
                                    byte ng = (byte)Math.Max(0, Math.Min(255, (int)Math.Round(Convert.ToByte(fG.GetValue(c32)) * tg)));
                                    byte nb = (byte)Math.Max(0, Math.Min(255, (int)Math.Round(Convert.ToByte(fB.GetValue(c32)) * tb)));
                                    fR.SetValue(c32, nr);
                                    fG.SetValue(c32, ng);
                                    fB.SetValue(c32, nb);
                                    px.SetValue(c32, p);
                                }
                                ctx.MSetPixels32.Invoke(readTex, new object[] { px });
                                ctx.MApply.Invoke(readTex, null);
                            }
                        }
                    }
                }

                byte[] png = null;
                if (ctx.MEncodeStatic != null)
                    png = ctx.MEncodeStatic.Invoke(null, new object[] { readTex }) as byte[];
                else if (ctx.MEncodeInst != null)
                    png = ctx.MEncodeInst.Invoke(readTex, null) as byte[];
                if (png == null || png.Length < 40) return false;

                File.WriteAllBytes(outPath, png);
                return true;
            }
            catch
            {
                return false;
            }
            finally
            {
                try { ctx.PRtActive.SetValue(null, prevRt, null); } catch { }
                try { if (rt != null) ctx.MReleaseTemp.Invoke(null, new object[] { rt }); } catch { }
                try { if (readTex != null && ctx.MDestroyImm != null) ctx.MDestroyImm.Invoke(null, new object[] { readTex }); } catch { }
            }
        }

        static string CmdTechIcons(string arg)
        {
            string rawArg = (arg ?? "").Trim();
            bool forceOverwrite = false;
            if (rawArg.EndsWith(" FORCE", StringComparison.OrdinalIgnoreCase))
            {
                forceOverwrite = true;
                rawArg = rawArg.Substring(0, rawArg.Length - 6).Trim();
            }
            string outDir = rawArg.Trim('"');
            if (string.IsNullOrEmpty(outDir)) return "ERR empty-dir";
            try
            {
                if (!Directory.Exists(outDir)) Directory.CreateDirectory(outDir);
            }
            catch (Exception ex) { return "ERR mkdir:" + ex.Message; }

            IconExportCtx ctx = BuildIconExportCtx();
            if (!ctx.Ready) return "ERR unity-image-api-unavailable";

            object db = s_mDbGet != null ? s_mDbGet.Invoke(null, null) : null;
            if (db == null)
            {
                Type tDb = s_asmCs != null ? s_asmCs.GetType("Db", false) : null;
                MethodInfo mGet = tDb != null ? tDb.GetMethod("Get", ALL, null, Type.EmptyTypes, null) : null;
                if (mGet != null) db = mGet.Invoke(null, null);
            }
            if (db == null) return "ERR no-db";

            Type tDef = s_asmCs != null ? s_asmCs.GetType("Def", false) : null;
            MethodInfo mDefSprite = tDef != null ? tDef.GetMethod("GetUISprite", ALL, null, new Type[] { typeof(object), typeof(string), typeof(bool) }, null) : null;

            Type tAssets = s_asmCs != null ? s_asmCs.GetType("Assets", false) : null;
            Type tHashed = s_asmFp != null ? s_asmFp.GetType("HashedString", false) : null;
            ConstructorInfo cHashed = tHashed != null ? tHashed.GetConstructor(new Type[] { typeof(string) }) : null;
            MethodInfo mAssetsSprite = (tAssets != null && tHashed != null) ? tAssets.GetMethod("GetSprite", ALL, null, new Type[] { tHashed }, null) : null;

            int exported = 0, skipped = 0, failed = 0;

            object itemsRes = ReadMemberObj(db, "TechItems");
            IList items = ReadMemberObj(itemsRes, "resources") as IList;
            if (items != null)
            {
                for (int i = 0; i < items.Count; i++)
                {
                    object it = items[i];
                    if (it == null) continue;
                    string itemId = ReadMemberStr(it, "Id");
                    if (string.IsNullOrEmpty(itemId)) continue;
                    string outPath = Path.Combine(outDir, SafeIconFileName(itemId) + ".png");
                    try
                    {
                        if (!forceOverwrite && File.Exists(outPath) && new FileInfo(outPath).Length > 100)
                        {
                            skipped++;
                            continue;
                        }
                        object spriteObj = null;
                        object tintObj = null;
                        try
                        {
                            MethodInfo mGetUi2 = it.GetType().GetMethod("GetUISprite", ALL, null, new Type[] { typeof(string), typeof(bool) }, null);
                            if (mGetUi2 != null) spriteObj = mGetUi2.Invoke(it, new object[] { "ui", false });
                        }
                        catch { }
                        if (spriteObj == null)
                        {
                            try
                            {
                                MethodInfo mGetUi = it.GetType().GetMethod("GetUISprite", ALL, null, Type.EmptyTypes, null);
                                if (mGetUi != null) spriteObj = mGetUi.Invoke(it, null);
                            }
                            catch { }
                        }
                        if (spriteObj == null)
                        {
                            try
                            {
                                Delegate del = ReadMemberObj(it, "getUISprite") as Delegate;
                                if (del != null) spriteObj = del.DynamicInvoke(new object[] { "ui", false });
                            }
                            catch { }
                        }
                        if (spriteObj == null && mDefSprite != null)
                        {
                            try
                            {
                                object tup = mDefSprite.Invoke(null, new object[] { itemId, "ui", false });
                                if (tup != null)
                                {
                                    spriteObj = ReadMemberObj(tup, "first");
                                    tintObj = ReadMemberObj(tup, "second");
                                }
                            }
                            catch { }
                        }
                        if (spriteObj == null && mAssetsSprite != null && cHashed != null)
                        {
                            try
                            {
                                string iconName = ReadMemberStr(it, "spriteName");
                                if (string.IsNullOrEmpty(iconName)) iconName = itemId;
                                object hs = cHashed.Invoke(new object[] { iconName });
                                spriteObj = mAssetsSprite.Invoke(null, new object[] { hs });
                            }
                            catch { }
                        }
                        if (ExportSpriteToPng(ctx, spriteObj, tintObj, outPath)) exported++;
                        else failed++;
                    }
                    catch { failed++; }
                }
            }

            object research = null;
            Type tResearch = s_asmCs != null ? s_asmCs.GetType("Research", false) : null;
            if (tResearch != null)
            {
                FieldInfo fInst = tResearch.GetField("Instance", ALL);
                if (fInst != null) research = fInst.GetValue(null);
            }
            IList rtypes = GetResearchTypeList(research);
            if (rtypes != null)
            {
                for (int i = 0; i < rtypes.Count; i++)
                {
                    object rt = rtypes[i];
                    if (rt == null) continue;
                    string rid = ReadMemberStr(rt, "id");
                    if (string.IsNullOrEmpty(rid)) continue;
                    string outPath = Path.Combine(outDir, "__rtype_" + SafeIconFileName(rid) + ".png");
                    try
                    {
                        if (!forceOverwrite && File.Exists(outPath) && new FileInfo(outPath).Length > 100)
                        {
                            skipped++;
                            continue;
                        }
                        object spriteObj = ReadMemberObj(rt, "sprite");
                        if (ExportSpriteToPng(ctx, spriteObj, null, outPath)) exported++;
                        else failed++;
                    }
                    catch { failed++; }
                }
            }

            return "OK exported=" + exported.ToString(CultureInfo.InvariantCulture) +
                   ",skipped=" + skipped.ToString(CultureInfo.InvariantCulture) +
                   ",failed=" + failed.ToString(CultureInfo.InvariantCulture);
        }

        static string CmdResearchPlanStep(string arg)
        {
            string trimmed = (arg ?? "").Trim();
            if (string.IsNullOrEmpty(trimmed)) return "OK NONE";
            string[] parts = trimmed.Split(new char[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            string csv = parts[0];
            bool force = parts.Length >= 2 && parts[1] == "1";

            Type tResearch = s_asmCs != null ? s_asmCs.GetType("Research", false) : null;
            Type tTech = s_asmCs != null ? s_asmCs.GetType("Tech", false) : null;
            if (tResearch == null || tTech == null) return "ERR no-research";
            FieldInfo fInst = tResearch.GetField("Instance", ALL);
            object research = fInst != null ? fInst.GetValue(null) : null;
            if (research == null) return "ERR not-in-save";

            MethodInfo mGetOrAdd = tResearch.GetMethod("GetOrAdd", ALL, null, new Type[] { tTech }, null);
            MethodInfo mSetActive = tResearch.GetMethod("SetActiveResearch", ALL, null, new Type[] { tTech, typeof(bool) }, null);
            if (mGetOrAdd == null || mSetActive == null) return "ERR no-methods";

            if (!force)
            {
                try
                {
                    MethodInfo mAct = tResearch.GetMethod("GetActiveResearch", ALL, null, Type.EmptyTypes, null);
                    object actTi = mAct != null ? mAct.Invoke(research, null) : null;
                    if (actTi != null)
                    {
                        MethodInfo mComp = actTi.GetType().GetMethod("IsComplete", ALL, null, Type.EmptyTypes, null);
                        bool done = mComp != null && (bool)mComp.Invoke(actTi, null);
                        if (!done) return "OK BUSY:" + ReadMemberStr(ReadMemberObj(actTi, "tech"), "Id");
                    }
                    MethodInfo mTgt = tResearch.GetMethod("GetTargetResearch", ALL, null, Type.EmptyTypes, null);
                    object tgtTi = mTgt != null ? mTgt.Invoke(research, null) : null;
                    if (tgtTi != null)
                    {
                        MethodInfo mComp = tgtTi.GetType().GetMethod("IsComplete", ALL, null, Type.EmptyTypes, null);
                        bool done = mComp != null && (bool)mComp.Invoke(tgtTi, null);
                        if (!done) return "OK BUSY:" + ReadMemberStr(ReadMemberObj(tgtTi, "tech"), "Id");
                    }
                }
                catch { }
            }

            object db = s_mDbGet != null ? s_mDbGet.Invoke(null, null) : null;
            if (db == null)
            {
                Type tDb = s_asmCs.GetType("Db", false);
                MethodInfo mGet = tDb != null ? tDb.GetMethod("Get", ALL, null, Type.EmptyTypes, null) : null;
                if (mGet != null) db = mGet.Invoke(null, null);
            }
            IList techs = ReadMemberObj(ReadMemberObj(db, "Techs"), "resources") as IList;
            if (techs == null) return "ERR no-techs";

            Dictionary<string, object> byId = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < techs.Count; i++)
            {
                object tk = techs[i];
                string id = ReadMemberStr(tk, "Id");
                if (!string.IsNullOrEmpty(id) && !byId.ContainsKey(id)) byId[id] = tk;
            }

            string[] ids = csv.Split(new char[] { ',' }, StringSplitOptions.RemoveEmptyEntries);
            int matched = 0;
            List<string> missingIds = new List<string>();
            for (int i = 0; i < ids.Length; i++)
            {
                string id = ids[i].Trim();
                object tk;
                if (!byId.TryGetValue(id, out tk) || tk == null)
                {
                    if (!string.IsNullOrEmpty(id)) missingIds.Add(id);
                    continue;
                }
                matched++;
                object ti = mGetOrAdd.Invoke(research, new object[] { tk });
                bool comp = false;
                if (ti != null)
                {
                    MethodInfo mComp = ti.GetType().GetMethod("IsComplete", ALL, null, Type.EmptyTypes, null);
                    if (mComp != null) comp = (bool)mComp.Invoke(ti, null);
                }
                if (comp) continue;

                try
                {
                    mSetActive.Invoke(research, new object[] { tk, true });
                }
                catch (Exception ex)
                {
                    Exception inner = ex;
                    while (inner.InnerException != null) inner = inner.InnerException;
                    return "ERR set-failed:" + id + ":" + inner.Message.Replace('\r', ' ').Replace('\n', ' ');
                }

                string skipTail = missingIds.Count > 0 ? ("|skipped:" + string.Join(",", missingIds.ToArray())) : "";
                string warnTail = "";
                try
                {
                    IList reqs = ReadMemberObj(tk, "requiredTech") as IList;
                    if (reqs != null && reqs.Count > 0)
                    {
                        List<string> unmet = new List<string>();
                        for (int r = 0; r < reqs.Count; r++)
                        {
                            object rk = reqs[r];
                            if (rk == null) continue;
                            string rid = ReadMemberStr(rk, "Id");
                            object rti = mGetOrAdd.Invoke(research, new object[] { rk });
                            bool rdone = false;
                            if (rti != null)
                            {
                                MethodInfo mRc = rti.GetType().GetMethod("IsComplete", ALL, null, Type.EmptyTypes, null);
                                if (mRc != null) rdone = (bool)mRc.Invoke(rti, null);
                            }
                            if (!rdone && !string.IsNullOrEmpty(rid)) unmet.Add(rid);
                        }
                        if (unmet.Count > 0) warnTail = "|prereq_pending:" + string.Join(",", unmet.ToArray());
                    }
                }
                catch { }

                return "OK SET:" + id + skipTail + warnTail;
            }

            if (matched > 0)
                return "OK ALLDONE" + (missingIds.Count > 0 ? ("|skipped:" + string.Join(",", missingIds.ToArray())) : "");
            return "OK NONE" + (missingIds.Count > 0 ? (":" + string.Join(",", missingIds.ToArray())) : "");
        }

        static string CmdResearchCancel()
        {
            Type tResearch = s_asmCs != null ? s_asmCs.GetType("Research", false) : null;
            Type tTech = s_asmCs != null ? s_asmCs.GetType("Tech", false) : null;
            if (tResearch == null || tTech == null) return "ERR no-research";
            FieldInfo fInst = tResearch.GetField("Instance", ALL);
            object research = fInst != null ? fInst.GetValue(null) : null;
            if (research == null) return "ERR not-in-save";
            MethodInfo mCancel = tResearch.GetMethod("CancelResearch", ALL, null, new Type[] { tTech, typeof(bool) }, null);
            if (mCancel == null) return "ERR no-cancel";
            MethodInfo mAct = tResearch.GetMethod("GetActiveResearch", ALL, null, Type.EmptyTypes, null);
            object actTi = mAct != null ? mAct.Invoke(research, null) : null;
            object actTech = ReadMemberObj(actTi, "tech");
            if (actTech != null)
            {
                mCancel.Invoke(research, new object[] { actTech, false });
                return "OK cancelled";
            }
            return "OK idle";
        }

        static void InitScreenReflection()
        {
            if (s_asmCore == null || s_pScreenFullScreenMode != null) return;
            try
            {
                s_tScreen = s_asmCore.GetType("UnityEngine.Screen", false);
                s_tFullScreenMode = s_asmCore.GetType("UnityEngine.FullScreenMode", false);
                if (s_tScreen != null)
                {
                    s_pScreenFullScreenMode = s_tScreen.GetProperty("fullScreenMode", ALL);
                    s_pScreenWidth = s_tScreen.GetProperty("width", ALL);
                    s_pScreenHeight = s_tScreen.GetProperty("height", ALL);
                }
            }
            catch { }
        }

        static string CmdDisplayMode(string arg)
        {
            InitScreenReflection();
            if (s_pScreenFullScreenMode == null || s_tFullScreenMode == null)
                return "ERR no-screen-api";
            try
            {
                object modeObj = s_pScreenFullScreenMode.GetValue(null, null);
                int modeVal = modeObj != null ? Convert.ToInt32(modeObj, CultureInfo.InvariantCulture) : -1;
                string modeName = modeObj != null ? modeObj.ToString() : "Unknown";
                int w = s_pScreenWidth != null ? Convert.ToInt32(s_pScreenWidth.GetValue(null, null), CultureInfo.InvariantCulture) : 0;
                int h = s_pScreenHeight != null ? Convert.ToInt32(s_pScreenHeight.GetValue(null, null), CultureInfo.InvariantCulture) : 0;

                if (!string.IsNullOrEmpty(arg) && string.Equals(arg.Trim(), "borderless", StringComparison.OrdinalIgnoreCase))
                {
                    if (modeVal == 0)
                    {
                        s_pScreenFullScreenMode.SetValue(null, Enum.ToObject(s_tFullScreenMode, 1), null);
                        return "OK switched:FullScreenWindow";
                    }
                    return "OK already:" + modeName;
                }
                return string.Format(CultureInfo.InvariantCulture, "OK mode:{0}|{1}|{2}x{3}", modeVal, modeName, w, h);
            }
            catch (Exception ex)
            {
                return "ERR displaymode:" + SanitizeFieldToken(ex.Message);
            }
        }

        static string CmdPrintPod(string arg)
        {
            if (s_tImmigration == null) return "ERR no-immigration-type";
            object inst = null;
            if (s_fImmigrationInst != null && s_fImmigrationInst.IsStatic)
                inst = s_fImmigrationInst.GetValue(null);
            else if (s_pImmigrationInst != null && s_pImmigrationInst.GetGetMethod(true) != null && s_pImmigrationInst.GetGetMethod(true).IsStatic)
                inst = s_pImmigrationInst.GetValue(null, null);
            if (inst == null) return "ERR no-immigration-instance";
            if (s_fTimeBeforeSpawn == null && s_pTimeBeforeSpawn == null)
                return "ERR no-timeBeforeSpawn";

            float oldValue = 0f;
            if (s_fTimeBeforeSpawn != null)
            {
                oldValue = Convert.ToSingle(s_fTimeBeforeSpawn.GetValue(inst));
                s_fTimeBeforeSpawn.SetValue(inst, 0f);
            }
            else
            {
                oldValue = Convert.ToSingle(s_pTimeBeforeSpawn.GetValue(inst, null));
                s_pTimeBeforeSpawn.SetValue(inst, 0f, null);
            }
            return "OK printpod:" + oldValue.ToString("0.0", CultureInfo.InvariantCulture);
        }

        static string CmdStudyAll()
        {
            if (s_fStudyStudied == null) return "ERR no-studied-field";
            HashSet<object> list = new HashSet<object>();
            if (s_fCompGeysers != null && s_fGeyserStudyable != null)
            {
                try
                {
                    object gComp = s_fCompGeysers.GetValue(null);
                    if (gComp != null)
                    {
                        Type gt = gComp.GetType();
                        PropertyInfo piItems = gt.GetProperty("Items", ALL);
                        if (piItems != null)
                        {
                            IList geysers = piItems.GetValue(gComp, null) as IList;
                            if (geysers != null)
                            {
                                for (int i = 0; i < geysers.Count; i++)
                                {
                                    object g = geysers[i];
                                    if (g == null) continue;
                                    object st = s_fGeyserStudyable.GetValue(g);
                                    if (st != null) list.Add(st);
                                }
                            }
                        }
                        else
                        {
                            MethodInfo mWorldIds = gt.GetMethod("GetWorldsIds", ALL, null, Type.EmptyTypes, null)
                                ?? gt.GetMethod("GetWorldIds", ALL, null, Type.EmptyTypes, null);
                            MethodInfo mGetItems = gt.GetMethod("GetItems", ALL, null, new Type[] { typeof(int) }, null);
                            if (mWorldIds != null && mGetItems != null)
                            {
                                IEnumerable wids = mWorldIds.Invoke(gComp, null) as IEnumerable;
                                if (wids != null)
                                {
                                    foreach (object widObj in wids)
                                    {
                                        IList geysers = mGetItems.Invoke(gComp, new object[] { widObj }) as IList;
                                        if (geysers == null) continue;
                                        for (int i = 0; i < geysers.Count; i++)
                                        {
                                            object g = geysers[i];
                                            if (g == null) continue;
                                            object st = s_fGeyserStudyable.GetValue(g);
                                            if (st != null) list.Add(st);
                                        }
                                    }
                                }
                            }
                        }
                    }
                }
                catch { }
            }
            if (s_mUnityFindObjects != null && s_tStudyable != null)
            {
                try
                {
                    Array found = s_mUnityFindObjects.Invoke(null, new object[] { s_tStudyable }) as Array;
                    if (found != null)
                    {
                        for (int i = 0; i < found.Length; i++)
                        {
                            object st = found.GetValue(i);
                            if (st != null) list.Add(st);
                        }
                    }
                }
                catch { }
            }

            int total = 0, studied = 0;
            foreach (object st in list)
            {
                if (st == null) continue;
                total++;
                try
                {
                    object sv = s_fStudyStudied.GetValue(st);
                    if (sv is bool && (bool)sv) continue;
                    s_fStudyStudied.SetValue(st, true);
                    if (s_fStudyMarked != null) s_fStudyMarked.SetValue(st, false);
                    if (s_mStudyCancel != null) { try { s_mStudyCancel.Invoke(st, null); } catch { } }
                    if (s_mStudyRefresh != null) { try { s_mStudyRefresh.Invoke(st, null); } catch { } }
                    if (s_mStudyTrigger != null) { try { s_mStudyTrigger.Invoke(st, new object[] { -1436775550, null }); } catch { } }
                    studied++;
                }
                catch { }
            }
            return "OK studied:" + studied + "/" + total;
        }

        static List<object> SnapshotAttributeModifiers(object ai)
        {
            List<object> result = new List<object>();
            if (ai == null || s_fAttrInstMods == null) return result;
            try
            {
                object raw = s_fAttrInstMods.GetValue(ai);
                if (raw == null) return result;
                IList list = raw as IList;
                if (list != null)
                {
                    for (int k = 0; k < list.Count; k++)
                    {
                        object item = list[k];
                        if (item != null) result.Add(item);
                    }
                    return result;
                }
                Type rt = raw.GetType();
                if (s_fArrRefElems == null) s_fArrRefElems = rt.GetField("elements", ALL);
                if (s_fArrRefSize == null) s_fArrRefSize = rt.GetField("sizeImpl", ALL);
                if (s_fArrRefElems != null && s_fArrRefSize != null)
                {
                    Array arr = s_fArrRefElems.GetValue(raw) as Array;
                    int sz = Convert.ToInt32(s_fArrRefSize.GetValue(raw), CultureInfo.InvariantCulture);
                    int n = arr != null ? Math.Min(sz, arr.Length) : 0;
                    for (int k = 0; k < n; k++)
                    {
                        object item = arr.GetValue(k);
                        if (item != null) result.Add(item);
                    }
                    return result;
                }
                if (s_mArrRefCount == null) s_mArrRefCount = rt.GetMethod("get_Count", ALL, null, Type.EmptyTypes, null);
                if (s_mArrRefItem == null) s_mArrRefItem = rt.GetMethod("get_Item", ALL, null, new Type[] { typeof(int) }, null);
                if (s_mArrRefCount != null && s_mArrRefItem != null)
                {
                    int cnt = Convert.ToInt32(s_mArrRefCount.Invoke(raw, null), CultureInfo.InvariantCulture);
                    for (int k = 0; k < cnt; k++)
                    {
                        object item = s_mArrRefItem.Invoke(raw, new object[] { k });
                        if (item != null) result.Add(item);
                    }
                }
            }
            catch { }
            return result;
        }

        static string CmdWorkSpeed(string arg)
        {
            float bonus = 0f;
            float.TryParse(arg, NumberStyles.Float, CultureInfo.InvariantCulture, out bonus);
            if (bonus < 0f) bonus = 0f;

            IList minions = GetLiveMinions();
            if (minions == null) return "ERR no-minions";
            int n = 0;
            for (int i = 0; i < minions.Count; i++)
            {
                object mi = minions[i];
                if (mi == null) continue;
                object modComp = s_mGetComponent.Invoke(mi, new object[] { s_tModifiers });
                if (modComp == null) continue;
                object attrs = s_fModAttrs.GetValue(modComp);
                if (attrs == null) continue;
                for (int a = 0; a < s_workAttrIds.Length; a++)
                {
                    string aid = s_workAttrIds[a];
                    object ai = s_mAttrsGet.Invoke(attrs, new object[] { aid });
                    if (ai == null) continue;
                    List<object> mods = SnapshotAttributeModifiers(ai);
                    for (int m = mods.Count - 1; m >= 0; m--)
                    {
                        object mod = mods[m];
                        if (mod == null) continue;
                        string desc = s_fAttrModDesc.GetValue(mod) as string;
                        if (string.Equals(desc, "TrainerWork", StringComparison.Ordinal))
                            s_mAttrInstRemove.Invoke(ai, new object[] { mod });
                    }
                    if (bonus > 0f)
                    {
                        object newMod = s_cAttrMod6.Invoke(new object[] { aid, bonus, "TrainerWork", false, false, true });
                        s_mAttrInstAdd.Invoke(ai, new object[] { newMod });
                    }
                }
                n++;
            }
            return "OK workspeed:" + bonus.ToString("0", CultureInfo.InvariantCulture) + " n:" + n;
        }

        static string GetDupeNameAndModel(object mi, out string model)
        {
            model = "";
            string name = "";
            Type tMi = mi.GetType();
            try
            {
                MethodInfo mGp = tMi.GetMethod("GetProperName", ALL, null, Type.EmptyTypes, null);
                if (mGp != null) name = mGp.Invoke(mi, null) as string;
            }
            catch { }
            if (string.IsNullOrEmpty(name))
            {
                FieldInfo nf = tMi.GetField("name", ALL);
                if (nf != null) name = nf.GetValue(mi) as string;
            }
            try
            {
                FieldInfo mdf = tMi.GetField("model", ALL);
                object tag = mdf != null ? mdf.GetValue(mi) : null;
                if (tag != null)
                {
                    PropertyInfo pn = tag.GetType().GetProperty("Name", ALL);
                    model = pn != null ? (pn.GetValue(tag, null) as string) : tag.ToString();
                }
            }
            catch { }
            return (name ?? "").Replace('|', '/').Replace('\r', ' ').Replace('\n', ' ').Trim();
        }

        static int GetUnityInstanceId(object obj)
        {
            MethodInfo m = obj.GetType().GetMethod("GetInstanceID", ALL, null, Type.EmptyTypes, null);
            return m != null ? (int)m.Invoke(obj, null) : 0;
        }

        static object FindMinionByInstId(int instId)
        {
            IList minions = GetLiveMinions();
            if (minions == null) return null;
            for (int i = 0; i < minions.Count; i++)
            {
                object mi = minions[i];
                if (mi != null && GetUnityInstanceId(mi) == instId) return mi;
            }
            return null;
        }

        static string CmdDupeList()
        {
            IList minions = GetLiveMinions();
            if (minions == null) return "ERR no-minions";
            StringBuilder sb = new StringBuilder();
            sb.Append("OK dupes:").Append(minions.Count);
            for (int i = 0; i < minions.Count; i++)
            {
                object mi = minions[i];
                if (mi == null) continue;
                int instId = GetUnityInstanceId(mi);
                string model;
                string name = GetDupeNameAndModel(mi, out model);

                StringBuilder attrSb = new StringBuilder();
                object attrLvls = s_tAttrLevels != null ? s_mGetComponent.Invoke(mi, new object[] { s_tAttrLevels }) : null;
                if (attrLvls != null && s_mAttrLevelGet != null && s_fAttrLevelVal != null)
                {
                    for (int a = 0; a < s_dupeAttrIds.Length; a++)
                    {
                        string aid = s_dupeAttrIds[a];
                        object al = s_mAttrLevelGet.Invoke(attrLvls, new object[] { aid });
                        int lvl = al != null ? (int)s_fAttrLevelVal.GetValue(al) : 0;
                        if (attrSb.Length > 0) attrSb.Append(',');
                        attrSb.Append(aid).Append(':').Append(lvl);
                    }
                }

                StringBuilder trSb = new StringBuilder();
                object traitsComp = s_tTraits != null ? s_mGetComponent.Invoke(mi, new object[] { s_tTraits }) : null;
                if (traitsComp != null && s_fTraitList != null)
                {
                    IList tlist = s_fTraitList.GetValue(traitsComp) as IList;
                    if (tlist != null)
                    {
                        for (int t = 0; t < tlist.Count; t++)
                        {
                            object tr = tlist[t];
                            if (tr == null) continue;
                            string tid = ReadTraitId(tr);
                            string tname = s_mTraitGetName != null ? (s_mTraitGetName.Invoke(tr, null) as string ?? tid) : tid;
                            bool pos = s_fTraitPositive != null && (bool)s_fTraitPositive.GetValue(tr);
                            tname = CleanRichText(tname).Replace('|', '/').Replace(';', '，').Replace(':', '：');
                            string tdesc = ReadTraitDesc(tr, tid);
                            if (trSb.Length > 0) trSb.Append(';');
                            trSb.Append(tid).Append(':').Append(tname).Append(':').Append(pos ? "1" : "0").Append(':').Append(tdesc);
                        }
                    }
                }

                StringBuilder aptSb = new StringBuilder();
                if (s_tMinionResume != null && s_fMrAptBySg != null)
                {
                    try
                    {
                        object resume = GetUnityComponent(mi, s_tMinionResume);
                        IDictionary aptMap = resume != null ? (s_fMrAptBySg.GetValue(resume) as IDictionary) : null;
                        if (aptMap != null && aptMap.Count > 0)
                        {
                            Dictionary<int, object> sgByHash = BuildSkillGroupHashMap();
                            foreach (DictionaryEntry de in aptMap)
                            {
                                if (de.Key == null || de.Value == null) continue;
                                float fv = 0f;
                                try { fv = Convert.ToSingle(de.Value); } catch { }
                                if (fv <= 0f) continue;
                                int h = ReadHashedStringHash(de.Key);
                                object sg;
                                if (!sgByHash.TryGetValue(h, out sg) || sg == null) continue;
                                string sgId = ReadSkillGroupId(sg);
                                if (string.IsNullOrEmpty(sgId)) continue;
                                string sgName = ReadSkillGroupName(sg);
                                if (aptSb.Length > 0) aptSb.Append(',');
                                aptSb.Append(sgId).Append(':').Append(SanitizeProtoToken(sgName));
                            }
                        }
                    }
                    catch { }
                }

                sb.Append('\n')
                  .Append(instId).Append('|')
                  .Append(name).Append('|')
                  .Append(model ?? "").Append('|')
                  .Append(attrSb.ToString()).Append('|')
                  .Append(trSb.ToString()).Append('|')
                  .Append(aptSb.ToString());
            }
            return sb.ToString();
        }

        static string ReadTraitId(object tr)
        {
            if (tr == null) return "";
            for (Type t = tr.GetType(); t != null; t = t.BaseType)
            {
                FieldInfo f = t.GetField("Id", ALL | BindingFlags.DeclaredOnly);
                if (f != null) return f.GetValue(tr) as string ?? "";
                PropertyInfo p = t.GetProperty("Id", ALL | BindingFlags.DeclaredOnly);
                if (p != null) return p.GetValue(tr, null) as string ?? "";
            }
            return "";
        }

        static string ReadTraitDesc(object tr, string tid)
        {
            string raw = null;
            if (tr != null && s_mTraitGetTooltip != null)
            {
                try { raw = s_mTraitGetTooltip.Invoke(tr, null) as string; } catch { }
            }
            if (string.IsNullOrEmpty(raw) && tr != null && s_fTraitDesc != null)
            {
                try { raw = s_fTraitDesc.GetValue(tr) as string; } catch { }
            }
            if (string.IsNullOrEmpty(raw) && !string.IsNullOrEmpty(tid) && s_mStringsTryGet != null)
            {
                try
                {
                    object[] args = new object[] { "STRINGS.DUPLICANTS.TRAITS." + tid.ToUpperInvariant() + ".DESC", null };
                    if ((bool)s_mStringsTryGet.Invoke(null, args) && args[1] != null && s_fStringEntryVal != null)
                        raw = s_fStringEntryVal.GetValue(args[1]) as string;
                }
                catch { }
            }
            if (string.IsNullOrEmpty(raw)) return "";
            string clean = CleanRichText(raw);
            return clean.Replace("\r\n", "\n").Replace('\r', '\n').Replace("\n", "；")
                .Replace('|', '/').Replace(';', '，').Replace(':', '：').Trim();
        }

        static object GetDbTraitsSet()
        {
            if (s_mDbGet == null || s_fDbTraits == null) return null;
            object db = s_mDbGet.Invoke(null, null);
            return db != null ? s_fDbTraits.GetValue(db) : null;
        }

        static object ResolveTraitById(object dbTraits, string traitId)
        {
            if (dbTraits == null || string.IsNullOrEmpty(traitId)) return null;
            if (s_mResTryGet == null)
                s_mResTryGet = dbTraits.GetType().GetMethod("TryGet", ALL, null, new Type[] { typeof(string) }, null);
            if (s_mResTryGet != null)
            {
                try
                {
                    object found = s_mResTryGet.Invoke(dbTraits, new object[] { traitId });
                    if (found != null) return found;
                }
                catch { }
            }
            FieldInfo fr = dbTraits.GetType().GetField("resources", ALL);
            IList res = fr != null ? (fr.GetValue(dbTraits) as IList) : null;
            if (res != null)
            {
                for (int i = 0; i < res.Count; i++)
                {
                    object tr = res[i];
                    if (tr != null && string.Equals(ReadTraitId(tr), traitId, StringComparison.OrdinalIgnoreCase))
                        return tr;
                }
            }
            return null;
        }

        static string CmdTraitCatalog()
        {
            object dbTraits = GetDbTraitsSet();
            if (dbTraits == null) return "ERR no-db-traits";

            HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            List<string> rows = new List<string>();

            if (s_tDupStats != null)
            {
                string[,] cats = new string[,]
                {
                    { "GOODTRAITS", "正面特质" },
                    { "BADTRAITS", "负面特质" },
                    { "GENESHUFFLERTRAITS", "基因改造" },
                    { "BIONICUPGRADETRAITS", "仿生升级" },
                    { "BIONICBUGTRAITS", "仿生缺陷" },
                    { "JOYTRAITS", "愉悦反应" },
                    { "STRESSTRAITS", "压力反应" },
                    { "NEEDTRAITS", "生理需求" },
                    { "SPECIALTRAITS", "特殊特质" }
                };
                int n = cats.GetLength(0);
                for (int c = 0; c < n; c++)
                {
                    FieldInfo cf = s_tDupStats.GetField(cats[c, 0], ALL);
                    IEnumerable items = cf != null ? (cf.GetValue(null) as IEnumerable) : null;
                    if (items == null) continue;
                    foreach (object item in items)
                    {
                        if (item == null) continue;
                        string tid = item as string;
                        if (string.IsNullOrEmpty(tid))
                        {
                            FieldInfo fid = item.GetType().GetField("id", ALL) ?? item.GetType().GetField("Id", ALL);
                            if (fid != null) tid = fid.GetValue(item) as string;
                        }
                        if (string.IsNullOrEmpty(tid) || !seen.Add(tid)) continue;
                        object tr = ResolveTraitById(dbTraits, tid);
                        if (tr == null) continue;
                        string tname = s_mTraitGetName != null ? (s_mTraitGetName.Invoke(tr, null) as string ?? tid) : tid;
                        tname = CleanRichText(tname).Replace('|', '/').Replace('\r', ' ').Replace('\n', ' ');
                        bool pos = s_fTraitPositive != null && (bool)s_fTraitPositive.GetValue(tr);
                        string tdesc = ReadTraitDesc(tr, tid);
                        rows.Add(tid + "|" + tname + "|" + (pos ? "1" : "0") + "|" + cats[c, 1] + "|" + tdesc);
                    }
                }
            }

            if (rows.Count == 0)
            {
                FieldInfo fr = dbTraits.GetType().GetField("resources", ALL);
                IList res = fr != null ? (fr.GetValue(dbTraits) as IList) : null;
                if (res != null)
                {
                    for (int i = 0; i < res.Count; i++)
                    {
                        object tr = res[i];
                        if (tr == null) continue;
                        string tid = ReadTraitId(tr);
                        if (string.IsNullOrEmpty(tid) || !seen.Add(tid)) continue;
                        if (tid.IndexOf("BaseTrait", StringComparison.OrdinalIgnoreCase) >= 0 ||
                            tid.IndexOf("Critter", StringComparison.OrdinalIgnoreCase) >= 0 ||
                            tid.IndexOf("Room", StringComparison.OrdinalIgnoreCase) >= 0 ||
                            string.Equals(tid, "None", StringComparison.OrdinalIgnoreCase))
                            continue;
                        string tname = s_mTraitGetName != null ? (s_mTraitGetName.Invoke(tr, null) as string ?? tid) : tid;
                        tname = CleanRichText(tname).Replace('|', '/').Replace('\r', ' ').Replace('\n', ' ');
                        if (string.IsNullOrEmpty(tname)) continue;
                        bool pos = s_fTraitPositive != null && (bool)s_fTraitPositive.GetValue(tr);
                        string tdesc = ReadTraitDesc(tr, tid);
                        rows.Add(tid + "|" + tname + "|" + (pos ? "1" : "0") + "|特质|" + tdesc);
                    }
                }
            }

            return "OK traits:" + rows.Count + (rows.Count > 0 ? ("\n" + string.Join("\n", rows.ToArray())) : "");
        }

        static bool IsGameObjectActiveInHierarchy(object compOrGo)
        {
            if (!IsUnityAlive(compOrGo)) return false;
            try
            {
                object go = compOrGo;
                if (s_tComponent != null && s_tComponent.IsInstanceOfType(compOrGo) && s_pCompGameObject != null)
                    go = s_pCompGameObject.GetValue(compOrGo, null);
                if (!IsUnityAlive(go)) return false;
                if (s_pGoActiveInHierarchy != null)
                    return (bool)s_pGoActiveInHierarchy.GetValue(go, null);
                return true;
            }
            catch { return false; }
        }

        static Dictionary<int, object> BuildSkillGroupHashMap()
        {
            Dictionary<int, object> map = new Dictionary<int, object>();
            IList sgs = GetSkillGroupResources();
            if (sgs != null && s_fSgIdHash != null)
            {
                for (int i = 0; i < sgs.Count; i++)
                {
                    object sg = sgs[i];
                    if (sg == null) continue;
                    try
                    {
                        object hs = s_fSgIdHash.GetValue(sg);
                        if (hs != null) map[ReadHashedStringHash(hs)] = sg;
                    }
                    catch { }
                }
            }
            return map;
        }

        static object GetGameObjectFromMinion(object mi)
        {
            if (!IsUnityAlive(mi)) return null;
            if (s_tGameObject != null && s_tGameObject.IsInstanceOfType(mi)) return mi;
            if (s_pCompGameObject != null)
            {
                try { return s_pCompGameObject.GetValue(mi, null); } catch { }
            }
            return null;
        }

        static HashSet<string> GetStressTraitIdSet()
        {
            HashSet<string> set = CollectTraitPoolIds("STRESSTRAITS");
            set.Add("StressShocker");
            return set;
        }

        static HashSet<string> GetJoyTraitIdSet()
        {
            return CollectTraitPoolIds("JOYTRAITS");
        }

        static Type TryExtractComponentTypeFromTrait(object tr, string tid)
        {
            if (tr != null && s_fTraitOnAdd != null)
            {
                try
                {
                    Delegate d = s_fTraitOnAdd.GetValue(tr) as Delegate;
                    if (d != null)
                    {
                        Delegate[] list = d.GetInvocationList();
                        for (int i = 0; i < list.Length; i++)
                        {
                            MethodInfo mi = list[i].Method;
                            Type dt = mi != null ? mi.DeclaringType : null;
                            if (dt != null && dt.IsGenericType)
                            {
                                Type[] gargs = dt.GetGenericArguments();
                                if (gargs.Length == 1 && gargs[0] != null && s_tComponent != null && s_tComponent.IsAssignableFrom(gargs[0]))
                                    return gargs[0];
                            }
                        }
                    }
                }
                catch { }
            }
            string compName;
            if (!string.IsNullOrEmpty(tid) && s_componentTraitFallback.TryGetValue(tid, out compName) && s_asmCs != null)
            {
                try { return s_asmCs.GetType(compName, false); } catch { }
            }
            return null;
        }

        static List<string> CollectGrantedSkillIdsFromTrait(object tr, string tid)
        {
            List<string> skills = new List<string>();
            if (tr != null && s_fTraitOnAdd != null)
            {
                try
                {
                    Delegate d = s_fTraitOnAdd.GetValue(tr) as Delegate;
                    if (d != null)
                    {
                        Delegate[] list = d.GetInvocationList();
                        for (int i = 0; i < list.Length; i++)
                        {
                            object tgt = list[i].Target;
                            if (tgt == null) continue;
                            Type tt = tgt.GetType();
                            FieldInfo fOne = tt.GetField("skillId", ALL);
                            if (fOne != null)
                            {
                                string s1 = fOne.GetValue(tgt) as string;
                                if (!string.IsNullOrEmpty(s1) && !skills.Contains(s1)) skills.Add(s1);
                            }
                            FieldInfo fMany = tt.GetField("skillIds", ALL);
                            if (fMany != null)
                            {
                                IEnumerable arr = fMany.GetValue(tgt) as IEnumerable;
                                if (arr != null)
                                {
                                    foreach (object it in arr)
                                    {
                                        string sn = it as string;
                                        if (!string.IsNullOrEmpty(sn) && !skills.Contains(sn)) skills.Add(sn);
                                    }
                                }
                            }
                        }
                    }
                }
                catch { }
            }
            if (skills.Count == 0 && !string.IsNullOrEmpty(tid))
            {
                if (tid.StartsWith("GrantSkill_", StringComparison.OrdinalIgnoreCase))
                {
                    string sid = tid.Substring(11);
                    if (sid.Length > 0) skills.Add(sid);
                    if (string.Equals(tid, "GrantSkill_Swimming2", StringComparison.OrdinalIgnoreCase) && !skills.Contains("Swimming"))
                        skills.Add("Swimming");
                }
                else if (string.Equals(tid, "Minnow", StringComparison.OrdinalIgnoreCase))
                {
                    skills.Add("Swimming");
                }
            }
            return skills;
        }

        static void StopSingleSmiSafe(object smi, string reason)
        {
            if (smi == null) return;
            try
            {
                MethodInfo stopM = s_mSmiStopSm;
                if (stopM == null || !stopM.DeclaringType.IsInstanceOfType(smi))
                    stopM = smi.GetType().GetMethod("StopSM", ALL, null, new Type[] { typeof(string) }, null);
                if (stopM != null)
                    stopM.Invoke(smi, new object[] { reason });
            }
            catch { }
        }

        static void StopMatchingSmis(object mi, params string[] typeNameSubstrings)
        {
            if (!IsUnityAlive(mi) || typeNameSubstrings == null || typeNameSubstrings.Length == 0) return;
            if (s_tSmc == null || s_fSmcStateMachines == null) return;
            try
            {
                object smc = GetUnityComponent(mi, s_tSmc);
                if (!IsUnityAlive(smc)) return;
                IList rawList = s_fSmcStateMachines.GetValue(smc) as IList;
                if (rawList == null || rawList.Count == 0) return;
                List<object> snapshot = new List<object>(rawList.Count);
                for (int i = 0; i < rawList.Count; i++)
                {
                    if (rawList[i] != null) snapshot.Add(rawList[i]);
                }
                for (int i = 0; i < snapshot.Count; i++)
                {
                    object smi = snapshot[i];
                    string fullName = smi.GetType().FullName ?? smi.GetType().Name;
                    for (int k = 0; k < typeNameSubstrings.Length; k++)
                    {
                        string pat = typeNameSubstrings[k];
                        if (!string.IsNullOrEmpty(pat) && fullName.IndexOf(pat, StringComparison.OrdinalIgnoreCase) >= 0)
                        {
                            StopSingleSmiSafe(smi, "ONITrainer.RemoveTrait");
                            break;
                        }
                    }
                }
            }
            catch { }
        }

        static void RemoveTraitIdCaseInsensitive(object traitsComp, string tid)
        {
            if (traitsComp == null || string.IsNullOrEmpty(tid) || s_fTraitsIds == null) return;
            try
            {
                IList idList = s_fTraitsIds.GetValue(traitsComp) as IList;
                if (idList == null) return;
                for (int i = idList.Count - 1; i >= 0; i--)
                {
                    string s = idList[i] as string;
                    if (string.Equals(s, tid, StringComparison.OrdinalIgnoreCase))
                        idList.RemoveAt(i);
                }
            }
            catch { }
        }

        static void EnsureTraitIdSaved(object traitsComp, object traitObj, string tid)
        {
            if (traitsComp == null || traitObj == null || string.IsNullOrEmpty(tid) || s_fTraitsIds == null) return;
            try
            {
                bool shouldSave = true;
                if (s_fTraitShouldSave != null)
                {
                    try { shouldSave = (bool)s_fTraitShouldSave.GetValue(traitObj); } catch { shouldSave = true; }
                }
                if (!shouldSave) return;
                IList idList = s_fTraitsIds.GetValue(traitsComp) as IList;
                if (idList == null) return;
                for (int i = 0; i < idList.Count; i++)
                {
                    if (string.Equals(idList[i] as string, tid, StringComparison.OrdinalIgnoreCase))
                        return;
                }
                idList.Add(tid);
            }
            catch { }
        }

        static void ResyncChorePermissionsAndCancelForbidden(object mi, object traitsComp)
        {
            if (!IsUnityAlive(mi) || traitsComp == null || s_fTraitList == null || s_fTraitDisabledChores == null) return;
            try
            {
                IList tlist = s_fTraitList.GetValue(traitsComp) as IList;
                if (tlist == null) return;
                List<object> disabledGroups = new List<object>();
                HashSet<string> disabledIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                for (int i = 0; i < tlist.Count; i++)
                {
                    object tr = tlist[i];
                    if (tr == null) continue;
                    IEnumerable groups = s_fTraitDisabledChores.GetValue(tr) as IEnumerable;
                    if (groups == null) continue;
                    foreach (object cg in groups)
                    {
                        if (cg == null) continue;
                        string gid = ReadTraitId(cg);
                        if (!string.IsNullOrEmpty(gid) && disabledIds.Add(gid))
                            disabledGroups.Add(cg);
                    }
                }

                if (s_tChoreConsumer != null && s_mCcSetPermittedByTraits != null)
                {
                    object cc = GetUnityComponent(mi, s_tChoreConsumer);
                    if (IsUnityAlive(cc))
                    {
                        for (int i = 0; i < disabledGroups.Count; i++)
                        {
                            try { s_mCcSetPermittedByTraits.Invoke(cc, new object[] { disabledGroups[i], false }); }
                            catch { }
                        }
                    }
                }

                if (disabledIds.Count > 0 && s_tChoreDriver != null && s_mDriverGetCurChore != null && s_mDriverStopChore != null && s_pChoreChoreType != null && s_pChoreTypeGroups != null)
                {
                    object drv = GetUnityComponent(mi, s_tChoreDriver);
                    if (IsUnityAlive(drv))
                    {
                        object chore = s_mDriverGetCurChore.Invoke(drv, null);
                        if (chore != null)
                        {
                            object ctype = s_pChoreChoreType.GetValue(chore, null);
                            IEnumerable cgroups = ctype != null ? (s_pChoreTypeGroups.GetValue(ctype, null) as IEnumerable) : null;
                            if (cgroups != null)
                            {
                                bool forbidden = false;
                                foreach (object cg in cgroups)
                                {
                                    if (cg == null) continue;
                                    string gid = ReadTraitId(cg);
                                    if (!string.IsNullOrEmpty(gid) && disabledIds.Contains(gid))
                                    {
                                        forbidden = true;
                                        break;
                                    }
                                }
                                if (forbidden)
                                    s_mDriverStopChore.Invoke(drv, null);
                            }
                        }
                    }
                }
            }
            catch { }
        }

        static void ReinvokeTraitOnAddSafe(object mi, object tr)
        {
            if (!IsUnityAlive(mi) || tr == null || s_fTraitOnAdd == null) return;
            try
            {
                object go = GetGameObjectFromMinion(mi);
                if (!IsUnityAlive(go)) return;
                Delegate d = s_fTraitOnAdd.GetValue(tr) as Delegate;
                if (d != null) d.DynamicInvoke(go);
            }
            catch { }
        }

        static void RemoveTraitFromLiveDupe(object mi, object traitsComp, object tr)
        {
            if (!IsUnityAlive(mi) || traitsComp == null || tr == null || s_mTraitsRemove == null) return;
            string tid = ReadTraitId(tr);
            s_mTraitsRemove.Invoke(traitsComp, new object[] { tr });
            RemoveTraitIdCaseInsensitive(traitsComp, tid);

            // 1. Destroy attached component (CreateComponentTrait<T>, MinnowSwimmer, etc.)
            Type compType = TryExtractComponentTypeFromTrait(tr, tid);
            if (compType != null && s_tComponent != null && s_tComponent.IsAssignableFrom(compType))
            {
                try
                {
                    object comp = GetUnityComponent(mi, compType);
                    if (IsUnityAlive(comp))
                    {
                        MethodInfo rmMod = compType.GetMethod("RemoveModifiers", ALL, null, Type.EmptyTypes, null);
                        if (rmMod != null)
                        {
                            try { rmMod.Invoke(comp, null); } catch { }
                        }
                        if (s_tStateMachineComp != null && s_tStateMachineComp.IsInstanceOfType(comp) && s_mSmcGetSmi != null)
                        {
                            try
                            {
                                object smi = s_mSmcGetSmi.Invoke(comp, null);
                                StopSingleSmiSafe(smi, "ONITrainer.RemoveTrait");
                            }
                            catch { }
                        }
                        else
                        {
                            MethodInfo getSmiM = compType.GetMethod("GetSMI", ALL, null, Type.EmptyTypes, null);
                            if (getSmiM != null)
                            {
                                try
                                {
                                    object smi = getSmiM.Invoke(comp, null);
                                    StopSingleSmiSafe(smi, "ONITrainer.RemoveTrait");
                                }
                                catch { }
                            }
                        }
                        if (s_mUnityDestroy1 != null)
                            s_mUnityDestroy1.Invoke(null, new object[] { comp });
                    }
                }
                catch { }
            }

            // 2. Ungrant skills unless another remaining trait also grants the same skill
            List<string> grantedSkills = CollectGrantedSkillIdsFromTrait(tr, tid);
            if (grantedSkills.Count > 0 && s_tMinionResume != null && s_mMrUngrantSkill != null)
            {
                try
                {
                    HashSet<string> stillGranted = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    IList tlist = s_fTraitList != null ? (s_fTraitList.GetValue(traitsComp) as IList) : null;
                    if (tlist != null)
                    {
                        for (int i = 0; i < tlist.Count; i++)
                        {
                            object other = tlist[i];
                            if (other == null) continue;
                            List<string> oSkills = CollectGrantedSkillIdsFromTrait(other, ReadTraitId(other));
                            for (int j = 0; j < oSkills.Count; j++) stillGranted.Add(oSkills[j]);
                        }
                    }
                    object resume = GetUnityComponent(mi, s_tMinionResume);
                    if (IsUnityAlive(resume))
                    {
                        for (int i = 0; i < grantedSkills.Count; i++)
                        {
                            string sid = grantedSkills[i];
                            if (!stillGranted.Contains(sid))
                            {
                                try { s_mMrUngrantSkill.Invoke(resume, new object[] { sid }); } catch { }
                            }
                        }
                    }
                }
                catch { }
            }

            // 3. Stress/Joy reaction SMIs cleanup & re-activation of any remaining reaction trait
            HashSet<string> stressSet = GetStressTraitIdSet();
            if (!string.IsNullOrEmpty(tid) && stressSet.Contains(tid))
            {
                StopMatchingSmis(mi, "StressBehaviourMonitor+Instance");
                IList tlist = s_fTraitList != null ? (s_fTraitList.GetValue(traitsComp) as IList) : null;
                if (tlist != null)
                {
                    for (int i = 0; i < tlist.Count; i++)
                    {
                        object other = tlist[i];
                        if (other != null && stressSet.Contains(ReadTraitId(other)))
                        {
                            ReinvokeTraitOnAddSafe(mi, other);
                            break;
                        }
                    }
                }
            }
            HashSet<string> joySet = GetJoyTraitIdSet();
            if (!string.IsNullOrEmpty(tid) && joySet.Contains(tid))
            {
                StopMatchingSmis(mi, "JoyBehaviourMonitor+Instance", tid + "+Instance");
                IList tlist = s_fTraitList != null ? (s_fTraitList.GetValue(traitsComp) as IList) : null;
                if (tlist != null)
                {
                    for (int i = 0; i < tlist.Count; i++)
                    {
                        object other = tlist[i];
                        if (other != null && joySet.Contains(ReadTraitId(other)))
                        {
                            ReinvokeTraitOnAddSafe(mi, other);
                            break;
                        }
                    }
                }
            }

            // 4. Special cleanup: SunnyDisposition anim override & Minnow effect immunities
            if (string.Equals(tid, "SunnyDisposition", StringComparison.OrdinalIgnoreCase) &&
                s_tKAnimCtrlBase != null && s_mAssetsGetAnim != null && s_mKAnimRemoveOverrides != null && s_cHashedStringStr != null)
            {
                try
                {
                    object animCtrl = GetUnityComponent(mi, s_tKAnimCtrlBase);
                    object hs = s_cHashedStringStr.Invoke(new object[] { "anim_loco_happy_kanim" });
                    object animFile = hs != null ? s_mAssetsGetAnim.Invoke(null, new object[] { hs }) : null;
                    if (IsUnityAlive(animCtrl) && animFile != null)
                        s_mKAnimRemoveOverrides.Invoke(animCtrl, new object[] { animFile });
                }
                catch { }
            }
            if (string.Equals(tid, "Minnow", StringComparison.OrdinalIgnoreCase) &&
                s_tEffects != null && s_fDbEffects != null && s_mDbGet != null && s_mEffectsRemoveImmunity != null)
            {
                try
                {
                    object effComp = GetUnityComponent(mi, s_tEffects);
                    object db = s_mDbGet.Invoke(null, null);
                    object effSet = db != null ? s_fDbEffects.GetValue(db) : null;
                    if (IsUnityAlive(effComp) && effSet != null)
                    {
                        if (s_mEffectsSetTryGet == null)
                            s_mEffectsSetTryGet = effSet.GetType().GetMethod("TryGet", ALL, null, new Type[] { typeof(string) }, null);
                        if (s_mEffectsSetTryGet != null)
                        {
                            string[] eids = new string[] { "SoakingWet", "WetFeet" };
                            for (int i = 0; i < eids.Length; i++)
                            {
                                object effObj = s_mEffectsSetTryGet.Invoke(effSet, new object[] { eids[i] });
                                if (effObj != null)
                                    s_mEffectsRemoveImmunity.Invoke(effComp, new object[] { effObj, "Minnow" });
                            }
                        }
                    }
                }
                catch { }
            }

            // 5. Re-sync chore permissions & cancel active forbidden chore
            ResyncChorePermissionsAndCancelForbidden(mi, traitsComp);
        }

        static void AddTraitToLiveDupe(object mi, object traitsComp, object traitObj)
        {
            if (!IsUnityAlive(mi) || traitsComp == null || traitObj == null || s_mTraitsAdd == null) return;
            string tid = ReadTraitId(traitObj);

            // Prevent duplicate Stress/Joy reaction SMIs when adding a new reaction trait directly
            HashSet<string> stressSet = GetStressTraitIdSet();
            if (!string.IsNullOrEmpty(tid) && stressSet.Contains(tid) && s_fTraitList != null)
            {
                IList tlist = s_fTraitList.GetValue(traitsComp) as IList;
                if (tlist != null)
                {
                    for (int i = tlist.Count - 1; i >= 0; i--)
                    {
                        object other = tlist[i];
                        string oid = ReadTraitId(other);
                        if (other != null && stressSet.Contains(oid) && !string.Equals(oid, tid, StringComparison.OrdinalIgnoreCase))
                            RemoveTraitFromLiveDupe(mi, traitsComp, other);
                    }
                }
            }
            HashSet<string> joySet = GetJoyTraitIdSet();
            if (!string.IsNullOrEmpty(tid) && joySet.Contains(tid) && s_fTraitList != null)
            {
                IList tlist = s_fTraitList.GetValue(traitsComp) as IList;
                if (tlist != null)
                {
                    for (int i = tlist.Count - 1; i >= 0; i--)
                    {
                        object other = tlist[i];
                        string oid = ReadTraitId(other);
                        if (other != null && joySet.Contains(oid) && !string.Equals(oid, tid, StringComparison.OrdinalIgnoreCase))
                            RemoveTraitFromLiveDupe(mi, traitsComp, other);
                    }
                }
            }

            s_mTraitsAdd.Invoke(traitsComp, new object[] { traitObj });
            EnsureTraitIdSaved(traitsComp, traitObj, tid);
            ResyncChorePermissionsAndCancelForbidden(mi, traitsComp);
        }

        static void SetAptitudesOnLiveDupe(object mi, List<string> aptIds, out int writtenCount)
        {
            writtenCount = 0;
            if (!IsUnityAlive(mi) || s_tMinionResume == null) return;
            object resume = GetUnityComponent(mi, s_tMinionResume);
            if (!IsUnityAlive(resume)) return;

            IDictionary aptMap = s_fMrAptBySg != null ? (s_fMrAptBySg.GetValue(resume) as IDictionary) : null;
            if (aptMap != null) aptMap.Clear();
            if (s_fMrAptByRg != null)
            {
                try
                {
                    IDictionary rgMap = s_fMrAptByRg.GetValue(resume) as IDictionary;
                    if (rgMap != null) rgMap.Clear();
                }
                catch { }
            }

            if (aptIds != null)
            {
                HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                for (int i = 0; i < aptIds.Count; i++)
                {
                    string req = (aptIds[i] ?? "").Trim();
                    if (req.Length == 0 || !seen.Add(req)) continue;
                    object sg = FindSkillGroupById(req);
                    if (sg == null) continue;
                    object hs = null;
                    if (s_fSgIdHash != null)
                    {
                        try { hs = s_fSgIdHash.GetValue(sg); } catch { }
                    }
                    if (hs == null && s_cHashedStringStr != null)
                    {
                        try { hs = s_cHashedStringStr.Invoke(new object[] { ReadSkillGroupId(sg) }); } catch { }
                    }
                    if (hs == null) continue;
                    if (s_mMrSetAptitude != null)
                    {
                        s_mMrSetAptitude.Invoke(resume, new object[] { hs, 1f });
                        writtenCount++;
                    }
                    else if (aptMap != null)
                    {
                        aptMap[hs] = 1f;
                        writtenCount++;
                    }
                }
            }

            if (s_mMrUpdateExpectations != null)
            {
                try { s_mMrUpdateExpectations.Invoke(resume, null); } catch { }
            }
            if (s_mMrUpdateMorale != null)
            {
                try { s_mMrUpdateMorale.Invoke(resume, null); } catch { }
            }
        }

        static void RefreshDuplicantUiScreens(object mi)
        {
            if (IsUnityAlive(mi) && s_tMinionResume != null)
            {
                try
                {
                    object resume = GetUnityComponent(mi, s_tMinionResume);
                    if (IsUnityAlive(resume))
                    {
                        if (s_mMrUpdateExpectations != null) s_mMrUpdateExpectations.Invoke(resume, null);
                        if (s_mMrUpdateMorale != null) s_mMrUpdateMorale.Invoke(resume, null);
                    }
                }
                catch { }
            }

            if (s_fMgmtMenuInst != null && s_fMgmtMenuSkillsScreen != null)
            {
                try
                {
                    object mm = s_fMgmtMenuInst.GetValue(null);
                    object ss = IsUnityAlive(mm) ? s_fMgmtMenuSkillsScreen.GetValue(mm) : null;
                    if (IsUnityAlive(ss))
                    {
                        if (s_fSkillsScreenDirty != null) s_fSkillsScreenDirty.SetValue(ss, true);
                        if (IsGameObjectActiveInHierarchy(ss))
                        {
                            if (s_mSkillsScreenRefreshAll != null)
                                s_mSkillsScreenRefreshAll.Invoke(ss, null);
                            if (s_fSkillsScreenRows != null && s_tSkillMinionWidget != null && s_mSmwRefresh != null)
                            {
                                IList rows = s_fSkillsScreenRows.GetValue(ss) as IList;
                                if (rows != null)
                                {
                                    for (int i = 0; i < rows.Count; i++)
                                    {
                                        object rowGo = rows[i];
                                        if (!IsUnityAlive(rowGo)) continue;
                                        object smw = GetUnityComponent(rowGo, s_tSkillMinionWidget);
                                        if (IsUnityAlive(smw))
                                        {
                                            try { s_mSmwRefresh.Invoke(smw, null); } catch { }
                                        }
                                    }
                                }
                            }
                        }
                    }
                }
                catch { }
            }

            if (s_fCrewJobsInst != null)
            {
                try
                {
                    object cjs = s_fCrewJobsInst.GetValue(null);
                    if (IsUnityAlive(cjs))
                    {
                        if (s_fCrewJobsDirty != null) s_fCrewJobsDirty.SetValue(cjs, true);
                        if (IsGameObjectActiveInHierarchy(cjs) && s_mCrewJobsRefresh != null)
                            s_mCrewJobsRefresh.Invoke(cjs, null);
                    }
                }
                catch { }
            }

            if (s_fDetailsInst != null)
            {
                try
                {
                    object ds = s_fDetailsInst.GetValue(null);
                    if (IsUnityAlive(ds) && IsGameObjectActiveInHierarchy(ds) && s_pDetailsTarget != null)
                    {
                        object tgt = s_pDetailsTarget.GetValue(ds, null);
                        object miGo = GetGameObjectFromMinion(mi);
                        if (IsUnityAlive(tgt) && IsUnityAlive(miGo) && GetUnityInstanceId(tgt) == GetUnityInstanceId(miGo))
                        {
                            if (s_mDetailsRefresh != null)
                                s_mDetailsRefresh.Invoke(ds, new object[] { miGo });
                            if (s_tMinionPersPanel != null && s_mMppRefresh != null && s_mUnityFindObjects != null)
                            {
                                Array panels = s_mUnityFindObjects.Invoke(null, new object[] { s_tMinionPersPanel }) as Array;
                                if (panels != null)
                                {
                                    for (int i = 0; i < panels.Length; i++)
                                    {
                                        object pnl = panels.GetValue(i);
                                        if (IsUnityAlive(pnl) && IsGameObjectActiveInHierarchy(pnl))
                                        {
                                            try { s_mMppRefresh.Invoke(pnl, null); } catch { }
                                        }
                                    }
                                }
                            }
                        }
                    }
                }
                catch { }
            }
        }

        static string CmdSetAptitudes(string arg)
        {
            int sp = (arg ?? "").IndexOf(' ');
            if (sp <= 0) return "ERR args";
            int instId;
            if (!int.TryParse(arg.Substring(0, sp), NumberStyles.Integer, CultureInfo.InvariantCulture, out instId)) return "ERR bad-id";
            string rawApts = arg.Substring(sp + 1).Trim();
            object mi = FindMinionByInstId(instId);
            if (mi == null) return "ERR no-dupe";
            if (s_tMinionResume == null || s_fMrAptBySg == null) return "ERR no-resume";

            List<string> aptIds = new List<string>();
            if (!string.IsNullOrEmpty(rawApts) && !string.Equals(rawApts, "NONE", StringComparison.OrdinalIgnoreCase))
            {
                string[] parts = rawApts.Split(new char[] { ',' }, StringSplitOptions.RemoveEmptyEntries);
                for (int i = 0; i < parts.Length; i++)
                {
                    string id = parts[i].Trim();
                    if (id.Length > 0 && !aptIds.Contains(id)) aptIds.Add(id);
                }
            }
            int written;
            SetAptitudesOnLiveDupe(mi, aptIds, out written);
            if (aptIds.Count > 0 && written == 0) return "ERR no-valid-aptitudes";
            RefreshDuplicantUiScreens(mi);
            return "OK setapts:" + written.ToString(CultureInfo.InvariantCulture);
        }

        static string CmdAddTrait(string arg)
        {
            int sp = arg.IndexOf(' ');
            if (sp <= 0) return "ERR args";
            int instId;
            if (!int.TryParse(arg.Substring(0, sp), out instId)) return "ERR bad-id";
            string traitId = arg.Substring(sp + 1).Trim();
            if (string.IsNullOrEmpty(traitId)) return "ERR args";

            object mi = FindMinionByInstId(instId);
            if (mi == null) return "ERR no-dupe";
            object traitsComp = s_mGetComponent.Invoke(mi, new object[] { s_tTraits });
            if (traitsComp == null || s_mTraitsAdd == null) return "ERR no-traits";

            object dbTraits = GetDbTraitsSet();
            object traitObj = ResolveTraitById(dbTraits, traitId);
            if (traitObj == null) return "ERR unknown-trait";

            bool already = false;
            if (s_mTraitsHasStr != null)
            {
                try { already = (bool)s_mTraitsHasStr.Invoke(traitsComp, new object[] { ReadTraitId(traitObj) }); } catch { }
            }
            if (!already && s_fTraitList != null)
            {
                IList tlist = s_fTraitList.GetValue(traitsComp) as IList;
                if (tlist != null)
                {
                    for (int i = 0; i < tlist.Count; i++)
                    {
                        if (string.Equals(ReadTraitId(tlist[i]), traitId, StringComparison.OrdinalIgnoreCase))
                        {
                            already = true;
                            break;
                        }
                    }
                }
            }
            if (already) return "ERR already-has";

            AddTraitToLiveDupe(mi, traitsComp, traitObj);
            RefreshDuplicantUiScreens(mi);
            return "OK added:" + traitId;
        }

        static string CmdSetAttr(string arg)
        {
            string[] ps = arg.Split(new char[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            if (ps.Length < 3) return "ERR args";
            int instId, level;
            if (!int.TryParse(ps[0], out instId) || !int.TryParse(ps[2], out level)) return "ERR bad-num";
            if (level < 0) level = 0;
            if (level > 99) level = 99;
            object mi = FindMinionByInstId(instId);
            if (mi == null) return "ERR no-dupe";
            object attrLvls = s_mGetComponent.Invoke(mi, new object[] { s_tAttrLevels });
            if (attrLvls == null || s_mAttrLevelSet == null) return "ERR no-attrlevels";
            s_mAttrLevelSet.Invoke(attrLvls, new object[] { ps[1], level });
            return "OK setattr:" + ps[1] + "=" + level;
        }

        static string CmdRemoveTrait(string arg)
        {
            int sp = arg.IndexOf(' ');
            if (sp <= 0) return "ERR args";
            int instId;
            if (!int.TryParse(arg.Substring(0, sp), out instId)) return "ERR bad-id";
            string traitId = arg.Substring(sp + 1).Trim();
            object mi = FindMinionByInstId(instId);
            if (mi == null) return "ERR no-dupe";
            object traitsComp = s_mGetComponent.Invoke(mi, new object[] { s_tTraits });
            if (traitsComp == null || s_fTraitList == null || s_mTraitsRemove == null) return "ERR no-traits";
            IList tlist = s_fTraitList.GetValue(traitsComp) as IList;
            if (tlist == null) return "ERR empty";
            int removed = 0;
            for (int i = tlist.Count - 1; i >= 0; i--)
            {
                object tr = tlist[i];
                if (tr == null) continue;
                string tid = ReadTraitId(tr);
                if (string.Equals(tid, traitId, StringComparison.OrdinalIgnoreCase))
                {
                    RemoveTraitFromLiveDupe(mi, traitsComp, tr);
                    removed++;
                }
            }
            if (removed > 0) RefreshDuplicantUiScreens(mi);
            return removed > 0 ? ("OK removed:" + removed) : "ERR not-found";
        }

        static bool IsValidGameCell(int c)
        {
            if (c < 0 || s_mGridIsValidCell == null) return false;
            return (bool)s_mGridIsValidCell.Invoke(null, new object[] { c });
        }

        static bool TryGetSelectedCell(out int cell)
        {
            cell = -1;
            if (s_fSelectToolInst == null) return false;
            try
            {
                object st = s_fSelectToolInst.GetValue(null);
                if (st == null) return false;
                object sel = s_fSelectSelected != null ? s_fSelectSelected.GetValue(st) : null;
                if (sel != null)
                {
                    if (s_tCellSelObj != null && s_fCsoSelectedCell != null)
                    {
                        object cso = GetUnityComponent(sel, s_tCellSelObj);
                        if (IsUnityAlive(cso))
                        {
                            int sc = (int)s_fCsoSelectedCell.GetValue(cso);
                            if (IsValidGameCell(sc)) { cell = sc; s_lastTargetCell = sc; return true; }
                        }
                    }
                    if (s_mSelectGetSelectedCell != null)
                    {
                        int scg = (int)s_mSelectGetSelectedCell.Invoke(st, null);
                        if (IsValidGameCell(scg)) { cell = scg; s_lastTargetCell = scg; return true; }
                    }
                    if (s_fSelectCell != null)
                    {
                        int sc2 = (int)s_fSelectCell.GetValue(st);
                        if (IsValidGameCell(sc2)) { cell = sc2; s_lastTargetCell = sc2; return true; }
                    }
                    if (s_pCompTransform != null && s_mTrGetPos != null && s_mGridPosToCell != null)
                    {
                        object tr = s_pCompTransform.GetValue(sel, null);
                        object spos = tr != null ? s_mTrGetPos.Invoke(tr, null) : null;
                        if (spos != null)
                        {
                            int sc3 = (int)s_mGridPosToCell.Invoke(null, new object[] { spos });
                            if (IsValidGameCell(sc3)) { cell = sc3; s_lastTargetCell = sc3; return true; }
                        }
                    }
                }
                else
                {
                    if (s_mSelectGetSelectedCell != null)
                    {
                        int scg2 = (int)s_mSelectGetSelectedCell.Invoke(st, null);
                        if (IsValidGameCell(scg2)) { cell = scg2; s_lastTargetCell = scg2; return true; }
                    }
                    if (s_fSelectCell != null)
                    {
                        int sc4 = (int)s_fSelectCell.GetValue(st);
                        if (IsValidGameCell(sc4)) { cell = sc4; s_lastTargetCell = sc4; return true; }
                    }
                }
            }
            catch { }
            return false;
        }

        static bool TryGetCursorCell(out int cell)
        {
            cell = -1;
            bool appFocused = true;
            if (s_pAppIsFocused != null)
            {
                try { appFocused = (bool)s_pAppIsFocused.GetValue(null, null); } catch { }
            }
            bool modCaptured = false;
            if (s_fKInputDevToolFocus != null)
            {
                try { modCaptured = (bool)s_fKInputDevToolFocus.GetValue(null); } catch { }
            }

            // 1. If game window has focus AND Mod UI is not capturing input (e.g. F8 directly on map), live cursor is authoritative.
            if (appFocused && !modCaptured && s_fPcInst != null && s_mPcGetCursor != null && s_mGridPosToCell != null)
            {
                object pc = s_fPcInst.GetValue(null);
                if (pc != null)
                {
                    object pos = s_mPcGetCursor.Invoke(pc, null);
                    int c = (int)s_mGridPosToCell.Invoke(null, new object[] { pos });
                    if (IsValidGameCell(c)) { cell = c; s_lastTargetCell = c; return true; }
                }
            }

            // 2. When clicking a button in ONI-Trainer EXE (unfocused) OR in-game Mod UI (devToolFocus),
            //    prefer the tile/object currently selected in-game (white dashed selection box).
            if (TryGetSelectedCell(out cell))
                return true;

            // 3. Next, check CellSelectionObject.mouseCell (frozen automatically by ONI when window loses focus).
            if (s_tCellSelObj != null && s_fCsoMouseCell != null && s_mUnityFindObjects != null)
            {
                try
                {
                    Array csos = s_mUnityFindObjects.Invoke(null, new object[] { s_tCellSelObj }) as Array;
                    if (csos != null)
                    {
                        for (int i = 0; i < csos.Length; i++)
                        {
                            object cso = csos.GetValue(i);
                            if (cso == null) continue;
                            int mc = (int)s_fCsoMouseCell.GetValue(cso);
                            if (IsValidGameCell(mc)) { cell = mc; s_lastTargetCell = mc; return true; }
                        }
                    }
                }
                catch { }
            }

            // 4. Fallback to PlayerController.GetCursorPos or last valid cell.
            if (s_fPcInst != null && s_mPcGetCursor != null && s_mGridPosToCell != null)
            {
                object pc = s_fPcInst.GetValue(null);
                if (pc != null)
                {
                    object pos = s_mPcGetCursor.Invoke(pc, null);
                    int c = (int)s_mGridPosToCell.Invoke(null, new object[] { pos });
                    if (IsValidGameCell(c)) { cell = c; s_lastTargetCell = c; return true; }
                }
            }
            if (IsValidGameCell(s_lastTargetCell)) { cell = s_lastTargetCell; return true; }
            return false;
        }

        static bool TryCaptureCell(int cell, out CellUndoEntry entry)
        {
            entry = null;
            if (!IsValidGameCell(cell) || s_fGridElemIdx == null || s_mGridGetElemIdx == null ||
                s_fGridMass == null || s_mGridGetMass == null || s_fGridTemp == null || s_mGridGetTemp == null || s_fElements == null)
                return false;
            object idxerElem = s_fGridElemIdx.GetValue(null);
            object idxerMass = s_fGridMass.GetValue(null);
            object idxerTemp = s_fGridTemp.GetValue(null);
            IList elems = s_fElements.GetValue(null) as IList;
            if (idxerElem == null || idxerMass == null || idxerTemp == null || elems == null) return false;
            object[] cellArg = new object[] { cell };
            ushort idx = (ushort)s_mGridGetElemIdx.Invoke(idxerElem, cellArg);
            if (idx >= elems.Count) return false;
            object elem = elems[idx];
            object idObj = elem.GetType().GetField("id", ALL).GetValue(elem);
            if (idObj == null) return false;
            entry = new CellUndoEntry
            {
                Cell = cell,
                ElementHash = Convert.ToInt32(idObj),
                Mass = (float)s_mGridGetMass.Invoke(idxerMass, cellArg),
                Temperature = (float)s_mGridGetTemp.Invoke(idxerTemp, cellArg),
                DiseaseIdx = 255,
                DiseaseCount = 0
            };
            if (s_fGridDisIdx != null && s_mGridGetDisIdx != null)
            {
                object idxerDi = s_fGridDisIdx.GetValue(null);
                if (idxerDi != null) entry.DiseaseIdx = (byte)s_mGridGetDisIdx.Invoke(idxerDi, cellArg);
            }
            if (s_fGridDisCnt != null && s_mGridGetDisCnt != null)
            {
                object idxerDc = s_fGridDisCnt.GetValue(null);
                if (idxerDc != null) entry.DiseaseCount = (int)s_mGridGetDisCnt.Invoke(idxerDc, cellArg);
            }
            return true;
        }

        static object FindElementByHash(int hash)
        {
            if (s_fElements == null) return null;
            IList elems = s_fElements.GetValue(null) as IList;
            if (elems == null) return null;
            for (int i = 0; i < elems.Count; i++)
            {
                object elem = elems[i];
                if (elem == null) continue;
                object idObj = elem.GetType().GetField("id", ALL).GetValue(elem);
                if (idObj != null && Convert.ToInt32(idObj) == hash)
                    return elem.GetType().GetField("id", ALL).GetValue(elem);
            }
            return null;
        }

        static void PushUndo(UndoBatch batch)
        {
            if (batch == null || (batch.Cells.Count == 0 && batch.Conduits.Count == 0 && batch.SpawnedObjects.Count == 0)) return;
            s_undoStack.Add(batch);
            while (s_undoStack.Count > UNDO_LIMIT) s_undoStack.RemoveAt(0);
        }

        static string ResolveElementDisplayNameByHash(int hash)
        {
            try
            {
                if (s_fElements == null) return "";
                IList elems = s_fElements.GetValue(null) as IList;
                if (elems == null || elems.Count == 0) return "";
                Type te = elems[0].GetType();
                FieldInfo fid = te.GetField("id", ALL);
                FieldInfo fnm = te.GetField("<name>k__BackingField", ALL);
                if (fid == null) return "";
                for (int i = 0; i < elems.Count; i++)
                {
                    object el = elems[i];
                    if (el == null) continue;
                    object idv = fid.GetValue(el);
                    if (idv != null && Convert.ToInt32(idv, CultureInfo.InvariantCulture) == hash)
                    {
                        string raw = fnm != null ? (fnm.GetValue(el) as string) : "";
                        string clean = CleanRichText(raw);
                        if (!string.IsNullOrEmpty(clean)) return clean;
                        return idv.ToString();
                    }
                }
            }
            catch { }
            return "";
        }

        static int GetUndoCount()
        {
            return s_undoStack.Count;
        }

        static string CmdCellUndo()
        {
            if (s_undoStack.Count == 0) return "ERR empty-undo";
            UndoBatch batch = s_undoStack[s_undoStack.Count - 1];
            s_undoStack.RemoveAt(s_undoStack.Count - 1);
            int cells = 0, conduits = 0, objects = 0, failed = 0;
            for (int i = batch.SpawnedObjects.Count - 1; i >= 0; i--)
            {
                object go = batch.SpawnedObjects[i];
                if (!IsUnityAlive(go)) continue;
                try
                {
                    if (s_mUtilKDest1 != null) s_mUtilKDest1.Invoke(null, new object[] { go });
                    else if (s_mUnityDestroy1 != null) s_mUnityDestroy1.Invoke(null, new object[] { go });
                    objects++;
                }
                catch { failed++; }
            }
            for (int i = 0; i < batch.Conduits.Count; i++)
            {
                try
                {
                    ConduitUndoEntry e = batch.Conduits[i];
                    s_mFlowSetContents.Invoke(e.Flow, new object[] { e.Conduit, e.Contents });
                    conduits++;
                }
                catch { failed++; }
            }
            for (int i = 0; i < batch.Cells.Count; i++)
            {
                try
                {
                    CellUndoEntry e = batch.Cells[i];
                    object elemId = FindElementByHash(e.ElementHash);
                    if (elemId == null) { failed++; continue; }
                    s_mSimReplaceElem.Invoke(null, new object[] { e.Cell, elemId, null, e.Mass, e.Temperature, e.DiseaseIdx, e.DiseaseCount, -1 });
                    cells++;
                }
                catch { failed++; }
            }
            string lbl = (batch.Label ?? "").Replace('|', '/').Replace('\r', ' ').Replace('\n', ' ').Trim();
            return string.Format(CultureInfo.InvariantCulture,
                "OK cells:{0}|conduits:{1}|objects:{2}|failed:{3}|label:{4}",
                cells, conduits, objects, failed, lbl);
        }

        static string CmdCellSpawn(string arg)
        {
            string[] a = arg.Split(new char[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            if (a.Length != 4) return "ERR args";
            int cell, hash;
            float mass, tempK;
            if (!int.TryParse(a[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out cell) ||
                !int.TryParse(a[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out hash) ||
                !float.TryParse(a[2], NumberStyles.Float, CultureInfo.InvariantCulture, out mass) ||
                !float.TryParse(a[3], NumberStyles.Float, CultureInfo.InvariantCulture, out tempK))
                return "ERR args";
            if (!IsValidGameCell(cell)) return "ERR bad-cell";
            if (mass <= 0f) return "ERR mass";
            if (tempK < 1.5f || tempK > 9999f) return "ERR temp";
            object elemId = FindElementByHash(hash);
            if (elemId == null) return "ERR unknown-element";
            CellUndoEntry old;
            if (!TryCaptureCell(cell, out old)) return "ERR grid";
            if (s_fElements == null) return "ERR grid";
            IList elems = s_fElements.GetValue(null) as IList;
            if (elems == null) return "ERR grid";
            object idxerElem = s_fGridElemIdx.GetValue(null);
            if (idxerElem == null || s_mGridGetElemIdx == null) return "ERR grid";
            ushort idx = (ushort)s_mGridGetElemIdx.Invoke(idxerElem, new object[] { cell });
            if (idx >= elems.Count) return "ERR elem-idx";
            int st = Convert.ToInt32(elems[idx].GetType().GetField("state", ALL).GetValue(elems[idx])) & 3;
            if (st == 3) return "ERR solid";
            s_mSimReplaceElem.Invoke(null, new object[] { cell, elemId, null, mass, tempK, (byte)255, 0, -1 });
            string spawnName = ResolveElementDisplayNameByHash(hash);
            if (string.IsNullOrEmpty(spawnName)) spawnName = elemId.ToString();
            UndoBatch batch = new UndoBatch
            {
                Label = "刷入 " + spawnName + " (" + mass.ToString("0.##", CultureInfo.InvariantCulture) + "kg)"
            };
            batch.Cells.Add(old);
            PushUndo(batch);
            return "OK spawned";
        }

        static bool HasObjectInLayer(int cell, object layer)
        {
            if (cell < 0 || layer == null || s_fGridObjects == null || s_mObjectLayerGetItem == null) return false;
            try
            {
                object indexer = s_fGridObjects.GetValue(null);
                if (indexer == null) return false;
                object obj = s_mObjectLayerGetItem.Invoke(indexer, new object[] { cell, layer });
                return obj != null;
            }
            catch { return false; }
        }

        static bool IsHardProtectedCell(int cell, int currentElementHash)
        {
            if (currentElementHash == 1838482828) return true; // Unobtanium / 中子质（永久保护）
            if (HasObjectInLayer(cell, s_layerBuilding) || HasObjectInLayer(cell, s_layerFoundation) ||
                HasObjectInLayer(cell, s_layerMinion) || HasObjectInLayer(cell, s_layerCritter) ||
                HasObjectInLayer(cell, s_layerPlant)) return true;
            int width = s_fGridW != null ? (int)s_fGridW.GetValue(null) : 0;
            if (width > 0 && IsValidGameCell(cell - width) &&
                (HasObjectInLayer(cell - width, s_layerMinion) || HasObjectInLayer(cell - width, s_layerCritter))) return true;
            return false;
        }

        static string CmdCellSolid(string arg)
        {
            string[] a = arg.Split(new char[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            if (a.Length < 3 || a.Length > 4) return "ERR args";
            int hash;
            float mass, tempK;
            bool force = a.Length == 4 && a[3] == "1";
            if (!int.TryParse(a[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out hash) ||
                !float.TryParse(a[1], NumberStyles.Float, CultureInfo.InvariantCulture, out mass) ||
                !float.TryParse(a[2], NumberStyles.Float, CultureInfo.InvariantCulture, out tempK))
                return "ERR args";
            if (hash == 1838482828) return "ERR protected";
            int cell;
            if (!TryGetCursorCell(out cell)) return "ERR bad-cell";
            if (mass <= 0f || tempK < 1.5f || tempK > 9999f) return "ERR args";
            object elemId = FindElementByHash(hash);
            if (elemId == null) return "ERR unknown-element";
            if (s_fElements == null) return "ERR grid";
            IList elems = s_fElements.GetValue(null) as IList;
            if (elems == null) return "ERR grid";
            object targetElem = null;
            for (int i = 0; i < elems.Count; i++)
            {
                object e = elems[i];
                if (e == null) continue;
                object id = e.GetType().GetField("id", ALL).GetValue(e);
                if (id != null && Convert.ToInt32(id) == hash) { targetElem = e; break; }
            }
            if (targetElem == null) return "ERR unknown-element";
            int targetState = Convert.ToInt32(targetElem.GetType().GetField("state", ALL).GetValue(targetElem)) & 3;
            if (targetState != 3) return "ERR target-not-solid";
            CellUndoEntry old;
            if (!TryCaptureCell(cell, out old)) return "ERR grid";
            // Buildings, foundation tiles, critters, dupes, plants and Neutronium are ALWAYS protected.
            if (IsHardProtectedCell(cell, old.ElementHash)) return "ERR protected";
            object curElemObj = (old.ElementHash != 0) ? FindElementByHash(old.ElementHash) : null;
            int oldState = 0;
            object idxerElem = s_fGridElemIdx.GetValue(null);
            if (idxerElem != null && s_mGridGetElemIdx != null)
            {
                ushort idx = (ushort)s_mGridGetElemIdx.Invoke(idxerElem, new object[] { cell });
                if (idx < elems.Count)
                    oldState = Convert.ToInt32(elems[idx].GetType().GetField("state", ALL).GetValue(elems[idx])) & 3;
            }
            if (!force && oldState == 3) return "ERR solid-exists";
            s_mSimReplaceElem.Invoke(null, new object[] { cell, elemId, null, mass, tempK, (byte)255, 0, -1 });
            string solidName = ResolveElementDisplayNameByHash(hash);
            if (string.IsNullOrEmpty(solidName)) solidName = elemId.ToString();
            UndoBatch batch = new UndoBatch
            {
                Label = "生成固体 " + solidName + " (" + mass.ToString("0.##", CultureInfo.InvariantCulture) + "kg)"
            };
            batch.Cells.Add(old);
            PushUndo(batch);
            return "OK solid-placed";
        }

        static object GetGameInstance()
        {
            if (s_tGame == null) return null;
            if (s_pGameInstance != null && s_pGameInstance.GetGetMethod(true) != null && s_pGameInstance.GetGetMethod(true).IsStatic)
                return s_pGameInstance.GetValue(null, null);
            if (s_fGameInstance != null && s_fGameInstance.IsStatic) return s_fGameInstance.GetValue(null);
            return null;
        }

        static string CmdConduitVac(string arg)
        {
            int center;
            if (!TryGetCursorCell(out center)) return "ERR bad-cell";
            if (s_tGame == null || s_tConduitFlow == null || s_tConduitContents == null ||
                s_fConduitSoaInfo == null || s_mSoaGetConduit == null || s_mFlowGetContents == null ||
                s_mFlowSetContents == null || s_mFlowHasConduit == null || s_fConduitContentsEmpty == null)
                return "ERR no-conduit-api";
            object game = GetGameInstance();
            if (game == null) return "ERR no-game";
            string mode = (arg ?? "").Trim().ToLowerInvariant();
            if (mode.Length == 0) mode = "both";

            string lbl = mode == "liquid" ? "清理液管"
                : (mode == "gas" ? "清理气管"
                : (mode == "mixed" ? "清理连通杂质"
                : (mode == "segment" ? "抽空整段管道" : "抽空单格管道")));
            UndoBatch batch = new UndoBatch { Label = lbl };
            int cleared = 0;
            if (mode == "mixed")
            {
                cleared += ClearSegmentConduit(game, s_fLiquidConduitFlow, s_fLiquidConduitSys, center, batch, true);
                cleared += ClearSegmentConduit(game, s_fGasConduitFlow, s_fGasConduitSys, center, batch, true);
            }
            else if (mode == "segment")
            {
                cleared += ClearSegmentConduit(game, s_fLiquidConduitFlow, s_fLiquidConduitSys, center, batch, false);
                cleared += ClearSegmentConduit(game, s_fGasConduitFlow, s_fGasConduitSys, center, batch, false);
            }
            else
            {
                if (mode == "both" || mode == "liquid")
                    cleared += ClearSingleConduit(game, s_fLiquidConduitFlow, center, batch);
                if (mode == "both" || mode == "gas")
                    cleared += ClearSingleConduit(game, s_fGasConduitFlow, center, batch);
            }
            if (cleared == 0) return mode == "mixed" ? "ERR no-mixed-conduit" : "ERR no-conduit";
            batch.Label = lbl + " (" + cleared + "格)";
            PushUndo(batch);
            return "OK cleared:" + cleared;
        }

        static int ClearSingleConduit(object game, FieldInfo flowField, int cell, UndoBatch batch)
        {
            if (flowField == null) return 0;
            object flow = flowField.GetValue(game);
            if (flow == null || !(bool)s_mFlowHasConduit.Invoke(flow, new object[] { cell })) return 0;
            object soa = s_fConduitSoaInfo.GetValue(flow);
            if (soa == null) return 0;
            object conduit = s_mSoaGetConduit.Invoke(soa, new object[] { cell });
            object contents = s_mFlowGetContents.Invoke(flow, new object[] { conduit });
            if (s_pConduitContentsMass != null && (float)s_pConduitContentsMass.GetValue(contents, null) <= 0f) return 0;
            object empty = s_fConduitContentsEmpty.GetValue(null);
            s_mFlowSetContents.Invoke(flow, new object[] { conduit, empty });
            batch.Conduits.Add(new ConduitUndoEntry { Flow = flow, Conduit = conduit, Contents = contents, Cell = cell });
            return 1;
        }

        static List<int> CollectConnectedConduitCells(object game, object flow, FieldInfo sysField, int startCell, int maxCells)
        {
            List<int> cells = new List<int>();
            if (flow == null || s_fGridW == null || s_fGridC == null) return cells;
            if (!(bool)s_mFlowHasConduit.Invoke(flow, new object[] { startCell })) return cells;
            int width = (int)s_fGridW.GetValue(null);
            int count = (int)s_fGridC.GetValue(null);
            if (width <= 0 || count <= 0) return cells;
            int height = count / width;

            object sys = sysField != null ? sysField.GetValue(game) : null;
            HashSet<int> seen = new HashSet<int>();
            Queue<int> queue = new Queue<int>();
            seen.Add(startCell);
            queue.Enqueue(startCell);

            while (queue.Count > 0 && cells.Count < maxCells)
            {
                int c = queue.Dequeue();
                cells.Add(c);
                int x = c % width, y = c / width;

                int connMask = -1;
                if (sys != null && s_mSysGetConnections != null)
                {
                    try { connMask = Convert.ToInt32(s_mSysGetConnections.Invoke(sys, new object[] { c, true })); }
                    catch { connMask = -1; }
                }

                // UtilityConnections: Left=1, Right=2, Up=4, Down=8
                int[] cand = new int[4];
                cand[0] = (x > 0 && (connMask < 0 || (connMask & 1) != 0)) ? (c - 1) : -1;
                cand[1] = (x + 1 < width && (connMask < 0 || (connMask & 2) != 0)) ? (c + 1) : -1;
                cand[2] = (y + 1 < height && (connMask < 0 || (connMask & 4) != 0)) ? (c + width) : -1;
                cand[3] = (y > 0 && (connMask < 0 || (connMask & 8) != 0)) ? (c - width) : -1;

                for (int k = 0; k < 4; k++)
                {
                    int nc = cand[k];
                    if (nc < 0 || nc >= count || seen.Contains(nc)) continue;
                    if ((bool)s_mFlowHasConduit.Invoke(flow, new object[] { nc }))
                    {
                        seen.Add(nc);
                        queue.Enqueue(nc);
                    }
                }
            }
            return cells;
        }

        static int ClearSegmentConduit(object game, FieldInfo flowField, FieldInfo sysField, int startCell, UndoBatch batch, bool mixedOnly)
        {
            if (flowField == null) return 0;
            object flow = flowField.GetValue(game);
            if (flow == null) return 0;
            object soa = s_fConduitSoaInfo.GetValue(flow);
            if (soa == null) return 0;

            List<int> cells = CollectConnectedConduitCells(game, flow, sysField, startCell, 4096);
            if (cells.Count == 0) return 0;

            Dictionary<int, float> massByElement = new Dictionary<int, float>();
            List<ConduitUndoEntry> samples = new List<ConduitUndoEntry>();
            for (int i = 0; i < cells.Count; i++)
            {
                int c = cells[i];
                object conduit = s_mSoaGetConduit.Invoke(soa, new object[] { c });
                object contents = s_mFlowGetContents.Invoke(flow, new object[] { conduit });
                if (contents == null || s_fConduitContentsElement == null || s_pConduitContentsMass == null) continue;
                object elemObj = s_fConduitContentsElement.GetValue(contents);
                if (elemObj == null) continue;
                int hash = Convert.ToInt32(elemObj);
                float mass = (float)s_pConduitContentsMass.GetValue(contents, null);
                if (mass <= 0f) continue;
                float old;
                massByElement.TryGetValue(hash, out old);
                massByElement[hash] = old + mass;
                samples.Add(new ConduitUndoEntry { Flow = flow, Conduit = conduit, Contents = contents, Cell = c });
            }
            if (samples.Count == 0) return 0;

            int dominant = 0;
            if (mixedOnly)
            {
                if (massByElement.Count <= 1) return 0;
                float dominantMass = -1f;
                foreach (KeyValuePair<int, float> kv in massByElement)
                    if (kv.Value > dominantMass) { dominant = kv.Key; dominantMass = kv.Value; }
            }

            object empty = s_fConduitContentsEmpty.GetValue(null);
            int cleared = 0;
            for (int i = 0; i < samples.Count; i++)
            {
                ConduitUndoEntry e = samples[i];
                if (mixedOnly)
                {
                    object elemObj = s_fConduitContentsElement.GetValue(e.Contents);
                    if (elemObj != null && Convert.ToInt32(elemObj) == dominant) continue;
                }
                s_mFlowSetContents.Invoke(e.Flow, new object[] { e.Conduit, empty });
                batch.Conduits.Add(e);
                cleared++;
            }
            return cleared;
        }

        static string CmdCellTemp(string arg)
        {
            float deltaC;
            if (!float.TryParse(arg, NumberStyles.Float, CultureInfo.InvariantCulture, out deltaC))
                return "ERR bad-delta";
            int cell;
            if (!TryGetCursorCell(out cell)) return "ERR bad-cell";
            if (s_mSimReplaceElem == null) return "ERR no-sim";
            if (s_fGridElemIdx == null || s_mGridGetElemIdx == null ||
                s_fGridMass == null || s_mGridGetMass == null ||
                s_fGridTemp == null || s_mGridGetTemp == null || s_fElements == null)
                return "ERR grid";

            object idxerElem = s_fGridElemIdx.GetValue(null);
            object idxerMass = s_fGridMass.GetValue(null);
            object idxerTemp = s_fGridTemp.GetValue(null);
            IList elems = s_fElements.GetValue(null) as IList;
            if (idxerElem == null || idxerMass == null || idxerTemp == null || elems == null) return "ERR grid";

            object boxedCell = cell;
            object[] cellArg = new object[] { boxedCell };
            ushort idx = (ushort)s_mGridGetElemIdx.Invoke(idxerElem, cellArg);
            if (idx >= elems.Count) return "ERR elem-idx";
            object elem = elems[idx];
            Type te = elem.GetType();
            int st = Convert.ToInt32(te.GetField("state", ALL).GetValue(elem)) & 3;
            if (st == 3) return "ERR solid";
            float mass = (float)s_mGridGetMass.Invoke(idxerMass, cellArg);
            if (st == 0 || mass <= 0f) return "ERR vacuum";

            object elemIdEnum = te.GetField("id", ALL).GetValue(elem);
            FieldInfo fElName = te.GetField("<name>k__BackingField", ALL);
            string elemName = CleanRichText(fElName != null ? (fElName.GetValue(elem) as string) : "");
            if (string.IsNullOrEmpty(elemName)) elemName = elemIdEnum != null ? elemIdEnum.ToString() : "物质";

            float curK = (float)s_mGridGetTemp.Invoke(idxerTemp, cellArg);
            float newK = curK + deltaC;
            if (newK < 1.5f) newK = 1.5f;
            if (newK > 9999f) newK = 9999f;
            byte di = 255;
            int dc = 0;
            if (s_fGridDisIdx != null && s_mGridGetDisIdx != null)
            {
                object idxerDi = s_fGridDisIdx.GetValue(null);
                if (idxerDi != null) di = (byte)s_mGridGetDisIdx.Invoke(idxerDi, cellArg);
            }
            if (s_fGridDisCnt != null && s_mGridGetDisCnt != null)
            {
                object idxerDc = s_fGridDisCnt.GetValue(null);
                if (idxerDc != null) dc = (int)s_mGridGetDisCnt.Invoke(idxerDc, cellArg);
            }

            CellUndoEntry oldCell;
            if (!TryCaptureCell(cell, out oldCell)) return "ERR undo-capture";
            s_mSimReplaceElem.Invoke(null, new object[] { cell, elemIdEnum, null, mass, newK, di, dc, -1 });
            UndoBatch batch = new UndoBatch
            {
                Label = (deltaC >= 0f ? "升温 " : "降温 ") + elemName + " (" + deltaC.ToString("+0.#;-0.#;0", CultureInfo.InvariantCulture) + "℃)"
            };
            batch.Cells.Add(oldCell);
            PushUndo(batch);
            int gw = s_fGridW != null ? (int)s_fGridW.GetValue(null) : 0;
            string coord = gw > 0 ? ("(" + (cell % gw) + "," + (cell / gw) + ") ") : "";
            return string.Format(CultureInfo.InvariantCulture, "OK {0} {1}{2:0.#}℃ → {3:0.#}℃",
                elemName, coord, curK - 273.15f, newK - 273.15f);
        }

        static string CmdCellVac(string arg)
        {
            int radius = 0;
            int.TryParse(arg, out radius);
            if (radius < 0) radius = 0;
            if (radius > 3) radius = 3;
            int center;
            if (!TryGetCursorCell(out center)) return "ERR bad-cell";
            if (s_mSimReplaceElem == null || s_simVacuumEnum == null) return "ERR no-sim";
            if (s_fGridElemIdx == null || s_mGridGetElemIdx == null || s_fElements == null) return "ERR grid";

            int gridW = (int)s_fGridW.GetValue(null);
            int cellCount = (int)s_fGridC.GetValue(null);
            object idxerElem = s_fGridElemIdx.GetValue(null);
            IList elems = s_fElements.GetValue(null) as IList;
            if (gridW <= 0 || idxerElem == null || elems == null) return "ERR grid";

            int cx = center % gridW;
            int cy = center / gridW;
            int cleared = 0;
            int skippedSolid = 0;
            FieldInfo fState = elems[0].GetType().GetField("state", ALL);
            string vacLbl = radius == 0 ? "单格抽真空" : string.Format(CultureInfo.InvariantCulture, "{0}×{0} 抽真空", radius * 2 + 1);
            UndoBatch batch = new UndoBatch { Label = vacLbl };

            for (int dy = -radius; dy <= radius; dy++)
            {
                for (int dx = -radius; dx <= radius; dx++)
                {
                    int gx = cx + dx, gy = cy + dy;
                    if (gx < 0 || gx >= gridW || gy < 0) continue;
                    int c = gy * gridW + gx;
                    if (c < 0 || c >= cellCount) continue;
                    ushort idx = (ushort)s_mGridGetElemIdx.Invoke(idxerElem, new object[] { c });
                    if (idx >= elems.Count) continue;
                    int st = Convert.ToInt32(fState.GetValue(elems[idx])) & 3;
                    if (st == 3) { skippedSolid++; continue; }
                    CellUndoEntry oldCell;
                    if (!TryCaptureCell(c, out oldCell)) continue;
                    s_mSimReplaceElem.Invoke(null, new object[] { c, s_simVacuumEnum, null, 0f, 0f, (byte)255, 0, -1 });
                    batch.Cells.Add(oldCell);
                    cleared++;
                }
            }
            if (cleared > 0) PushUndo(batch);
            if (cleared == 0 && skippedSolid > 0) return "ERR solid";
            return string.Format(CultureInfo.InvariantCulture, "OK 已抽空 ({0},{1}) 共 {2} 格", cx, cy, cleared);
        }

        static string CmdPopFx(string text)
        {
            if (string.IsNullOrEmpty(text) || s_tPopFX == null || s_mPopSpawnFx == null) return "ERR no-popfx";
            object inst = s_fPopInst != null ? s_fPopInst.GetValue(null) : null;
            if (inst == null) return "ERR no-popfx-inst";
            if (s_fPopReady != null && !(bool)s_fPopReady.GetValue(inst)) return "ERR not-ready";
            object sprite = s_fPopSpritePlus != null ? s_fPopSpritePlus.GetValue(inst) : null;

            object offset = Activator.CreateInstance(s_tVec3);
            bool usedLastCell = false;
            if (s_lastTargetCell >= 0 && s_cVec3F3 != null && s_fGridW != null)
            {
                int gw = (int)s_fGridW.GetValue(null);
                if (gw > 0)
                {
                    offset = s_cVec3F3.Invoke(new object[] { (s_lastTargetCell % gw) + 0.5f, (s_lastTargetCell / gw) + 0.5f, 0f });
                    usedLastCell = true;
                }
            }
            if (!usedLastCell && s_fPcInst != null && s_mPcGetCursor != null)
            {
                object pc = s_fPcInst.GetValue(null);
                if (pc != null) offset = s_mPcGetCursor.Invoke(pc, null);
            }
            s_mPopSpawnFx.Invoke(inst, new object[] { sprite, text, null, offset, 2.0f, false, true });
            return "OK popfx";
        }

        // ==================== 生物 / 蛋 / 数据磁盘生成 ====================
        // 只走游戏原生链路：Assets.GetPrefab → Util.KInstantiate → PrimaryElement/WildnessMonitor → GameObject.SetActive，
        // 与 SandboxSpawnerTool.Place / IncubationMonitor.SpawnBaby / FertilityMonitor.LayEgg 的实现一致；
        // 不写 Grid、不改 Sim、不动 vtable，撤销走独立的生成栈（不影响 CELLUNDO）。
        sealed class SpawnCatalogRow
        {
            public string Kind = "";     // egg / baby / adult / item
            public string Id = "";
            public string Name = "";
            public string Link = "";     // egg→孵化出的生物；baby→成体；adult→对应蛋
            public string Species = "";  // CreatureBrain.species（蛋/幼崽沿链接回溯）
            public float DefaultTempC = 20f;
            public float ComfortMinC = float.NaN;
            public float ComfortMaxC = float.NaN;
        }

        static readonly List<SpawnCatalogRow> s_spawnCatalog = new List<SpawnCatalogRow>();
        static readonly Dictionary<string, SpawnCatalogRow> s_spawnById =
            new Dictionary<string, SpawnCatalogRow>(StringComparer.OrdinalIgnoreCase);
        const int SPAWN_MAX_CREATURES_PER_CALL = 20;
        const int SPAWN_MAX_ITEMS_PER_CALL = 500;

        static bool s_spawnApiReady;
        static MethodInfo s_mAssetsGetPrefabsWithTag, s_mDlcIsDlcListValid, s_mDlcIsExp1Active;
        static MethodInfo s_mKpidHasTag, s_mTrSetPos, s_mWildDebugTame, s_mWildTame;
        static FieldInfo s_fKpidRequiredDlc, s_fKpidForbiddenDlc;
        static FieldInfo s_fIncubDefSpawned, s_fBabyDefAdult, s_fFertDefEgg;
        static FieldInfo s_fCmpdefDefs, s_fBrainSpecies, s_fKbacSceneLayer;
        static FieldInfo s_fTempVulnWarnLow, s_fTempVulnWarnHigh;
        static PropertyInfo s_pSmcCmpdef, s_pDatabankId, s_pPeUnits, s_pPeTemp;
        static Type s_tIncubDef, s_tBabyDef, s_tFertDef, s_tWildDef, s_tWildInst, s_tCreatureBrain, s_tSceneLayer, s_tKbac, s_tCmpDef, s_tDatabankHelper, s_tTempVuln;
        static object s_spawnTagEgg, s_spawnTagCreature, s_spawnTagCreatureBrain;
        static object s_spawnTagHideFromSpawn, s_spawnTagDeprecated, s_spawnTagBaseMinion;
        static object s_sceneLayerCreatures, s_sceneLayerOre;

        static bool EnsureSpawnApi()
        {
            if (s_spawnApiReady) return true;
            if (s_asmCs == null || s_asmFp == null || s_asmCore == null) return false;
            try
            {
                if (s_tTag == null) s_tTag = s_asmFp.GetType("Tag", false);
                if (s_tTag == null) return false;
                if (s_cTagStr == null) s_cTagStr = s_tTag.GetConstructor(ALL, null, new Type[] { typeof(string) }, null);
                if (s_pTagName == null) s_pTagName = s_tTag.GetProperty("Name", ALL);
                if (s_tAssets == null) s_tAssets = s_asmCs.GetType("Assets", false);
                if (s_tAssets == null || s_cTagStr == null) return false;
                if (s_mAssetsGetPrefab == null)
                    s_mAssetsGetPrefab = s_tAssets.GetMethod("GetPrefab", ALL, null, new Type[] { s_tTag }, null);
                if (s_mAssetsGetPrefabsWithTag == null)
                    s_mAssetsGetPrefabsWithTag = s_tAssets.GetMethod("GetPrefabsWithTag", ALL, null, new Type[] { s_tTag }, null);

                Type tGameTags = s_asmCs.GetType("GameTags", false);
                if (tGameTags != null)
                {
                    FieldInfo fEgg = tGameTags.GetField("Egg", ALL);
                    FieldInfo fCre = tGameTags.GetField("Creature", ALL);
                    FieldInfo fBrain = tGameTags.GetField("CreatureBrain", ALL);
                    FieldInfo fHide = tGameTags.GetField("HideFromSpawnTool", ALL);
                    FieldInfo fDep = tGameTags.GetField("DeprecatedContent", ALL);
                    FieldInfo fMinion = tGameTags.GetField("BaseMinion", ALL);
                    if (fEgg != null) s_spawnTagEgg = fEgg.GetValue(null);
                    if (fCre != null) s_spawnTagCreature = fCre.GetValue(null);
                    if (fBrain != null) s_spawnTagCreatureBrain = fBrain.GetValue(null);
                    if (fHide != null) s_spawnTagHideFromSpawn = fHide.GetValue(null);
                    if (fDep != null) s_spawnTagDeprecated = fDep.GetValue(null);
                    if (fMinion != null) s_spawnTagBaseMinion = fMinion.GetValue(null);
                }

                if (s_tKPrefabId == null)
                    s_tKPrefabId = s_asmCs.GetType("KPrefabID", false) ?? s_asmFp.GetType("KPrefabID", false);
                if (s_tKPrefabId != null)
                {
                    if (s_fPrefabTag == null) s_fPrefabTag = s_tKPrefabId.GetField("PrefabTag", ALL);
                    if (s_fKpidRequiredDlc == null) s_fKpidRequiredDlc = s_tKPrefabId.GetField("requiredDlcIds", ALL);
                    if (s_fKpidForbiddenDlc == null) s_fKpidForbiddenDlc = s_tKPrefabId.GetField("forbiddenDlcIds", ALL);
                    if (s_mKpidHasTag == null) s_mKpidHasTag = s_tKPrefabId.GetMethod("HasTag", ALL, null, new Type[] { s_tTag }, null);
                }
                if (s_tKSelectable == null)
                    s_tKSelectable = s_asmCs.GetType("KSelectable", false) ?? s_asmFp.GetType("KSelectable", false);
                if (s_tKSelectable != null && s_mKSelectGetName == null)
                    s_mKSelectGetName = s_tKSelectable.GetMethod("GetName", ALL, null, Type.EmptyTypes, null);

                // StateMachineController + CmpDef (Monitor+Def 均挂在 cmpdef.defs 里，不是 Unity Component!)
                if (s_tSmc == null)
                    s_tSmc = s_asmCs.GetType("StateMachineController", false) ?? s_asmFp.GetType("StateMachineController", false);
                if (s_tSmc != null)
                {
                    if (s_pSmcCmpdef == null) s_pSmcCmpdef = s_tSmc.GetProperty("cmpdef", ALL);
                    if (s_fSmcStateMachines == null) s_fSmcStateMachines = s_tSmc.GetField("stateMachines", ALL);
                }
                if (s_tCmpDef == null)
                    s_tCmpDef = s_asmCs.GetType("StateMachineController+CmpDef", false) ?? s_asmFp.GetType("StateMachineController+CmpDef", false);
                if (s_tCmpDef != null && s_fCmpdefDefs == null)
                    s_fCmpdefDefs = s_tCmpDef.GetField("defs", ALL);

                if (s_tIncubDef == null) s_tIncubDef = s_asmCs.GetType("IncubationMonitor+Def", false);
                if (s_tIncubDef != null && s_fIncubDefSpawned == null)
                    s_fIncubDefSpawned = s_tIncubDef.GetField("spawnedCreature", ALL);
                if (s_tBabyDef == null) s_tBabyDef = s_asmCs.GetType("BabyMonitor+Def", false);
                if (s_tBabyDef != null && s_fBabyDefAdult == null)
                    s_fBabyDefAdult = s_tBabyDef.GetField("adultPrefab", ALL);
                if (s_tFertDef == null) s_tFertDef = s_asmCs.GetType("FertilityMonitor+Def", false);
                if (s_tFertDef != null && s_fFertDefEgg == null)
                    s_fFertDefEgg = s_tFertDef.GetField("eggPrefab", ALL);
                if (s_tWildDef == null) s_tWildDef = s_asmCs.GetType("WildnessMonitor+Def", false);
                if (s_tWildInst == null) s_tWildInst = s_asmCs.GetType("WildnessMonitor+Instance", false);
                if (s_tWildInst != null)
                {
                    if (s_mWildDebugTame == null) s_mWildDebugTame = s_tWildInst.GetMethod("DebugTame", ALL, null, Type.EmptyTypes, null);
                    if (s_mWildTame == null) s_mWildTame = s_tWildInst.GetMethod("Tame", ALL, null, Type.EmptyTypes, null);
                }

                if (s_tCreatureBrain == null) s_tCreatureBrain = s_asmCs.GetType("CreatureBrain", false);
                if (s_tCreatureBrain != null && s_fBrainSpecies == null)
                    s_fBrainSpecies = s_tCreatureBrain.GetField("species", ALL);

                if (s_tKbac == null) s_tKbac = s_asmCs.GetType("KBatchedAnimController", false);
                if (s_tKbac != null && s_fKbacSceneLayer == null)
                    s_fKbacSceneLayer = s_tKbac.GetField("sceneLayer", ALL);

                if (s_tDatabankHelper == null) s_tDatabankHelper = s_asmCs.GetType("DatabankHelper", false);
                if (s_tDatabankHelper != null && s_pDatabankId == null)
                    s_pDatabankId = s_tDatabankHelper.GetProperty("ID", ALL);

                if (s_tPrimaryElem == null) s_tPrimaryElem = s_asmCs.GetType("PrimaryElement", false);
                if (s_tPrimaryElem != null)
                {
                    if (s_pPeUnits == null) s_pPeUnits = s_tPrimaryElem.GetProperty("Units", ALL);
                    if (s_pPeTemp == null) s_pPeTemp = s_tPrimaryElem.GetProperty("Temperature", ALL);
                }
                if (s_tTempVuln == null) s_tTempVuln = s_asmCs.GetType("TemperatureVulnerable", false);
                if (s_tTempVuln != null)
                {
                    if (s_fTempVulnWarnLow == null) s_fTempVulnWarnLow = s_tTempVuln.GetField("internalTemperatureWarning_Low", ALL);
                    if (s_fTempVulnWarnHigh == null) s_fTempVulnWarnHigh = s_tTempVuln.GetField("internalTemperatureWarning_High", ALL);
                }
                if (s_tPickupable == null) s_tPickupable = s_asmCs.GetType("Pickupable", false);

                Type tDlc = s_asmCs.GetType("DlcManager", false);
                if (tDlc != null)
                {
                    if (s_mDlcIsContentActive == null)
                        s_mDlcIsContentActive = tDlc.GetMethod("IsContentActive", ALL, null, new Type[] { typeof(string) }, null);
                    if (s_mDlcIsDlcListValid == null)
                        s_mDlcIsDlcListValid = tDlc.GetMethod("IsDlcListValidForCurrentContent", ALL, null, new Type[] { typeof(string[]) }, null);
                    if (s_mDlcIsExp1Active == null)
                        s_mDlcIsExp1Active = tDlc.GetMethod("IsExpansion1Active", ALL, null, Type.EmptyTypes, null);
                }

                Type tElem = s_asmCs.GetType("Element", false);
                if (tElem != null)
                {
                    if (s_fElemState == null) s_fElemState = tElem.GetField("state", ALL);
                    if (s_fElemId == null) s_fElemId = tElem.GetField("id", ALL);
                }

                if (s_tGrid == null) s_tGrid = s_asmCs.GetType("Grid", false);
                if (s_tSceneLayer == null)
                    s_tSceneLayer = s_asmCs.GetType("Grid+SceneLayer", false) ?? s_asmCs.GetType("SceneLayer", false);
                if (s_tGrid != null && s_tSceneLayer != null)
                {
                    if (s_mGridCellToPosCBC == null)
                        s_mGridCellToPosCBC = s_tGrid.GetMethod("CellToPosCBC", ALL, null, new Type[] { typeof(int), s_tSceneLayer }, null);
                    if (s_mGridIsSolidCell == null)
                        s_mGridIsSolidCell = s_tGrid.GetMethod("IsSolidCell", ALL, null, new Type[] { typeof(int) }, null);
                    if (s_fGridW == null) s_fGridW = s_tGrid.GetField("WidthInCells", ALL);
                    if (s_fGridH == null) s_fGridH = s_tGrid.GetField("HeightInCells", ALL);
                    if (s_fGridCellSize == null) s_fGridCellSize = s_tGrid.GetField("CellSizeInMeters", ALL);
                }
                if (s_tSceneLayer != null)
                {
                    if (s_sceneLayerMove == null) { try { s_sceneLayerMove = Enum.Parse(s_tSceneLayer, "Move", false); } catch { } }
                    if (s_sceneLayerCreatures == null) { try { s_sceneLayerCreatures = Enum.Parse(s_tSceneLayer, "Creatures", false); } catch { } }
                    if (s_sceneLayerOre == null) { try { s_sceneLayerOre = Enum.Parse(s_tSceneLayer, "Ore", false); } catch { } }
                }

                // 保证 camera / pod 目标格定位所需字段已就绪
                if (s_tCamCtrl == null) s_tCamCtrl = s_asmCs.GetType("CameraController", false);
                if (s_tCamCtrl != null)
                {
                    if (s_fCamCtrlInst == null) s_fCamCtrlInst = s_tCamCtrl.GetField("<Instance>k__BackingField", ALL);
                    if (s_fCamBaseCamera == null) s_fCamBaseCamera = s_tCamCtrl.GetField("baseCamera", ALL);
                    if (s_pCamTargetPos == null) s_pCamTargetPos = s_tCamCtrl.GetProperty("targetPos", ALL);
                }
                if (s_tClusterMgr == null) s_tClusterMgr = s_asmCs.GetType("ClusterManager", false);
                if (s_tClusterMgr != null)
                {
                    if (s_fClusterMgrInst == null) s_fClusterMgrInst = s_tClusterMgr.GetField("Instance", ALL);
                    if (s_pClusterActiveWorldId == null) s_pClusterActiveWorldId = s_tClusterMgr.GetProperty("activeWorldId", ALL);
                }
                if (s_tComponents == null) s_tComponents = s_asmCs.GetType("Components", false);
                if (s_tComponents != null)
                {
                    if (s_fCompTelepads == null) s_fCompTelepads = s_tComponents.GetField("Telepads", ALL);
                    if (s_fCompWarpReceivers == null) s_fCompWarpReceivers = s_tComponents.GetField("WarpReceivers", ALL);
                    if (s_fCompRocketStations == null) s_fCompRocketStations = s_tComponents.GetField("RocketControlStations", ALL);
                }

                Type tGo = s_tGameObject != null ? s_tGameObject : ResolveUnityType("UnityEngine.GameObject");
                if (tGo == null) return false;
                s_tGameObject = tGo;
                if (s_mGoSetActive == null) s_mGoSetActive = tGo.GetMethod("SetActive", ALL, null, new Type[] { typeof(bool) }, null);
                if (s_mGoGetComp == null) s_mGoGetComp = tGo.GetMethod("GetComponent", ALL, null, new Type[] { typeof(Type) }, null);
                if (s_tVec3 == null) s_tVec3 = ResolveUnityType("UnityEngine.Vector3");
                if (s_tVec3 != null)
                {
                    if (s_cVec3F3 == null) s_cVec3F3 = s_tVec3.GetConstructor(ALL, null, new Type[] { typeof(float), typeof(float), typeof(float) }, null);
                    if (s_fVec3X == null) s_fVec3X = s_tVec3.GetField("x", ALL);
                    if (s_fVec3Y == null) s_fVec3Y = s_tVec3.GetField("y", ALL);
                    if (s_fVec3Z == null) s_fVec3Z = s_tVec3.GetField("z", ALL);
                }
                if (s_tComponent == null) s_tComponent = ResolveUnityType("UnityEngine.Component");
                if (s_tComponent != null && s_pCompTransform == null)
                    s_pCompTransform = s_tComponent.GetProperty("transform", ALL);
                Type tTransform = ResolveUnityType("UnityEngine.Transform");
                if (tTransform != null)
                {
                    if (s_mTrGetPos == null) s_mTrGetPos = tTransform.GetMethod("get_position", ALL, null, Type.EmptyTypes, null);
                    if (s_mTrSetPos == null && s_tVec3 != null) s_mTrSetPos = tTransform.GetMethod("set_position", ALL, null, new Type[] { s_tVec3 }, null);
                }
                Type tUtil = s_asmFp.GetType("Util", false);
                if (tUtil != null && s_tVec3 != null)
                {
                    if (s_mUtilKInst2 == null) s_mUtilKInst2 = tUtil.GetMethod("KInstantiate", ALL, null, new Type[] { tGo, s_tVec3 }, null);
                    if (s_mUtilKDest1 == null) s_mUtilKDest1 = tUtil.GetMethod("KDestroyGameObject", ALL, null, new Type[] { tGo }, null);
                }
                if (s_tGrid != null && s_tVec3 != null && s_mGridPosToCell == null)
                    s_mGridPosToCell = s_tGrid.GetMethod("PosToCell", ALL, null, new Type[] { s_tVec3 }, null);

                s_spawnApiReady = s_mAssetsGetPrefab != null && s_mAssetsGetPrefabsWithTag != null
                    && s_mUtilKInst2 != null && s_mGoSetActive != null && s_mGoGetComp != null
                    && s_mGridCellToPosCBC != null && s_tSceneLayer != null && s_fPrefabTag != null
                    && s_spawnTagEgg != null;
                return s_spawnApiReady;
            }
            catch { return false; }
        }

        static object GetSpawnComponent(object go, Type compType)
        {
            if (go == null || compType == null || s_mGoGetComp == null) return null;
            try
            {
                object c = s_mGoGetComp.Invoke(go, new object[] { compType });
                return IsUnityAlive(c) ? c : null;
            }
            catch { return null; }
        }

        static IList GetSpawnDefs(object go)
        {
            if (go == null || s_tSmc == null || s_pSmcCmpdef == null || s_fCmpdefDefs == null) return null;
            object smc = GetSpawnComponent(go, s_tSmc);
            if (smc == null) return null;
            try
            {
                object cmpdef = s_pSmcCmpdef.GetValue(smc, null);
                if (cmpdef == null) return null;
                return s_fCmpdefDefs.GetValue(cmpdef) as IList;
            }
            catch { return null; }
        }

        static object FindSpawnDef(object go, Type defType)
        {
            if (go == null || defType == null) return null;
            IList defs = GetSpawnDefs(go);
            if (defs == null) return null;
            for (int i = 0; i < defs.Count; i++)
            {
                object d = defs[i];
                if (d != null && defType.IsInstanceOfType(d)) return d;
            }
            return null;
        }

        static string ReadSpawnPrefabId(object go)
        {
            object kpid = GetSpawnComponent(go, s_tKPrefabId);
            if (kpid == null || s_fPrefabTag == null) return "";
            try { return SanitizeProtoToken(ReadTagNameRaw(s_fPrefabTag.GetValue(kpid))); }
            catch { return ""; }
        }

        static string ReadSpawnDefTag(FieldInfo field, object go, Type defType)
        {
            if (field == null || defType == null) return "";
            object def = FindSpawnDef(go, defType);
            if (def == null) return "";
            try { return SanitizeProtoToken(ReadTagNameRaw(field.GetValue(def))); }
            catch { return ""; }
        }

        static string ReadSpawnSpecies(object go)
        {
            if (go == null || s_tCreatureBrain == null || s_fBrainSpecies == null) return "";
            object brain = GetSpawnComponent(go, s_tCreatureBrain);
            if (brain == null) return "";
            try { return SanitizeProtoToken(ReadTagNameRaw(s_fBrainSpecies.GetValue(brain))); }
            catch { return ""; }
        }

        static string ReadSpawnDisplayName(object go, string id)
        {
            object sel = GetSpawnComponent(go, s_tKSelectable);
            if (sel != null && s_mKSelectGetName != null)
            {
                try
                {
                    string n = s_mKSelectGetName.Invoke(sel, null) as string;
                    if (!string.IsNullOrEmpty(n)) return SanitizeProtoToken(CleanRichText(n));
                }
                catch { }
            }
            string upper = (id ?? "").ToUpperInvariant();
            string[] keys = new string[]
            {
                "STRINGS.CREATURES.SPECIES." + upper + ".NAME",
                "STRINGS.CREATURES.SPECIES." + upper + ".EGG_NAME",
                "STRINGS.ITEMS.INDUSTRIAL_PRODUCTS." + upper + ".NAME",
                "STRINGS.ITEMS.INDUSTRIAL_PRODUCTS.ORBITAL_RESEARCH_DATABANK.NAME",
                "STRINGS.ITEMS.MISC." + upper + ".NAME",
                "STRINGS.ITEMS." + upper + ".NAME"
            };
            bool isDb = string.Equals(id, "ResearchDatabank", StringComparison.OrdinalIgnoreCase)
                || string.Equals(id, "OrbitalResearchDatabank", StringComparison.OrdinalIgnoreCase);
            for (int i = 0; i < keys.Length; i++)
            {
                if (i == 3 && !isDb) continue;
                string v = TryGetString(keys[i]);
                if (!string.IsNullOrEmpty(v)) return SanitizeProtoToken(CleanRichText(v));
            }
            object tag = GetOrCreateTagObj(id);
            if (tag != null)
            {
                string pn = GetTagDisplayName(tag);
                if (!string.IsNullOrEmpty(pn) && pn != "材料") return SanitizeProtoToken(CleanRichText(pn));
            }
            return SanitizeProtoToken(id);
        }

        static bool HasSpawnTag(object kpid, object tag)
        {
            if (kpid == null || tag == null || s_mKpidHasTag == null) return false;
            try { return (bool)s_mKpidHasTag.Invoke(kpid, new object[] { tag }); }
            catch { return false; }
        }

        static bool IsSpawnPrefabAvailable(object go, bool allowHideFromSpawnTool)
        {
            object kpid = GetSpawnComponent(go, s_tKPrefabId);
            if (kpid == null) return false;
            if (!allowHideFromSpawnTool && HasSpawnTag(kpid, s_spawnTagHideFromSpawn)) return false;
            if (HasSpawnTag(kpid, s_spawnTagDeprecated)) return false;
            if (HasSpawnTag(kpid, s_spawnTagBaseMinion)) return false;
            try
            {
                string[] req = s_fKpidRequiredDlc != null ? s_fKpidRequiredDlc.GetValue(kpid) as string[] : null;
                if (req != null && req.Length > 0 && s_mDlcIsDlcListValid != null)
                {
                    if (!(bool)s_mDlcIsDlcListValid.Invoke(null, new object[] { req })) return false;
                }
                string[] forb = s_fKpidForbiddenDlc != null ? s_fKpidForbiddenDlc.GetValue(kpid) as string[] : null;
                if (forb != null && forb.Length > 0 && s_mDlcIsContentActive != null)
                {
                    for (int i = 0; i < forb.Length; i++)
                    {
                        if (string.IsNullOrEmpty(forb[i])) continue;
                        if ((bool)s_mDlcIsContentActive.Invoke(null, new object[] { forb[i] })) return false;
                    }
                }
            }
            catch { }
            return true;
        }

        static IList InvokeAssetsPrefabsWithTag(object tag)
        {
            if (tag == null || s_mAssetsGetPrefabsWithTag == null) return null;
            try { return s_mAssetsGetPrefabsWithTag.Invoke(null, new object[] { tag }) as IList; }
            catch { return null; }
        }

        static object GetSpawnPrefabById(string id)
        {
            if (string.IsNullOrEmpty(id) || s_mAssetsGetPrefab == null) return null;
            object tag = GetOrCreateTagObj(id);
            if (tag == null) return null;
            try { return s_mAssetsGetPrefab.Invoke(null, new object[] { tag }); }
            catch { return null; }
        }

        static void AddSpawnRow(string kind, object go, string link, bool allowHideFromSpawnTool)
        {
            if (!IsUnityAlive(go)) return;
            string id = ReadSpawnPrefabId(go);
            if (string.IsNullOrEmpty(id) || s_spawnById.ContainsKey(id)) return;
            if (!IsSpawnPrefabAvailable(go, allowHideFromSpawnTool)) return;
            SpawnCatalogRow row = new SpawnCatalogRow();
            row.Kind = kind;
            row.Id = id;
            row.Name = ReadSpawnDisplayName(go, id);
            row.Link = link ?? "";
            row.Species = ReadSpawnSpecies(go);
            try
            {
                object pe = GetSpawnComponent(go, s_tPrimaryElem);
                if (pe != null && s_pPeTemp != null)
                {
                    float tk = Convert.ToSingle(s_pPeTemp.GetValue(pe, null), CultureInfo.InvariantCulture);
                    if (tk > 1f && tk < 9999f) row.DefaultTempC = tk - 273.15f;
                }
            }
            catch { }
            try
            {
                if (s_tTempVuln != null && s_fTempVulnWarnLow != null && s_fTempVulnWarnHigh != null)
                {
                    object tv = GetSpawnComponent(go, s_tTempVuln);
                    if (tv != null)
                    {
                        float loK = Convert.ToSingle(s_fTempVulnWarnLow.GetValue(tv), CultureInfo.InvariantCulture);
                        float hiK = Convert.ToSingle(s_fTempVulnWarnHigh.GetValue(tv), CultureInfo.InvariantCulture);
                        if (loK > 0.5f && hiK > loK && hiK < 9999f)
                        {
                            row.ComfortMinC = loK - 273.15f;
                            row.ComfortMaxC = hiK - 273.15f;
                        }
                    }
                }
            }
            catch { }
            if (string.IsNullOrEmpty(row.Name)) row.Name = id;
            s_spawnById[id] = row;
            s_spawnCatalog.Add(row);
        }

        static string GetActiveDatabankId()
        {
            if (s_pDatabankId != null)
            {
                try
                {
                    string id = s_pDatabankId.GetValue(null, null) as string;
                    if (!string.IsNullOrEmpty(id)) return id;
                }
                catch { }
            }
            bool exp1 = false;
            if (s_mDlcIsExp1Active != null)
            {
                try { exp1 = (bool)s_mDlcIsExp1Active.Invoke(null, null); }
                catch { }
            }
            return exp1 ? "OrbitalResearchDatabank" : "ResearchDatabank";
        }

        static int SpawnKindOrder(string kind)
        {
            if (kind == "egg") return 0;
            if (kind == "baby") return 1;
            if (kind == "adult") return 2;
            return 3;
        }

        static int CompareSpawnRows(SpawnCatalogRow a, SpawnCatalogRow b)
        {
            int ka = SpawnKindOrder(a.Kind), kb = SpawnKindOrder(b.Kind);
            if (ka != kb) return ka - kb;
            int c = string.Compare(a.Name, b.Name, StringComparison.CurrentCulture);
            if (c != 0) return c;
            return string.Compare(a.Id, b.Id, StringComparison.OrdinalIgnoreCase);
        }

        static void BuildSpawnCatalog()
        {
            s_spawnCatalog.Clear();
            s_spawnById.Clear();

            // 1. 蛋
            IList eggs = InvokeAssetsPrefabsWithTag(s_spawnTagEgg);
            if (eggs != null)
            {
                for (int i = 0; i < eggs.Count; i++)
                    AddSpawnRow("egg", eggs[i], ReadSpawnDefTag(s_fIncubDefSpawned, eggs[i], s_tIncubDef), false);
            }

            // 2. 幼崽 & 成体（用 StateMachineController.cmpdef.defs 判定 BabyMonitor.Def / FertilityMonitor.Def）
            IList creatures = InvokeAssetsPrefabsWithTag(s_spawnTagCreature);
            IList brains = InvokeAssetsPrefabsWithTag(s_spawnTagCreatureBrain);
            for (int pass = 0; pass < 2; pass++)
            {
                IList list = pass == 0 ? creatures : brains;
                if (list == null) continue;
                for (int i = 0; i < list.Count; i++)
                {
                    object go = list[i];
                    if (!IsUnityAlive(go)) continue;
                    string id = ReadSpawnPrefabId(go);
                    if (string.IsNullOrEmpty(id) || s_spawnById.ContainsKey(id)) continue;
                    if (FindSpawnDef(go, s_tBabyDef) != null)
                        AddSpawnRow("baby", go, ReadSpawnDefTag(s_fBabyDefAdult, go, s_tBabyDef), false);
                    else if (GetSpawnComponent(go, s_tCreatureBrain) != null || FindSpawnDef(go, s_tFertDef) != null)
                        AddSpawnRow("adult", go, ReadSpawnDefTag(s_fFertDefEgg, go, s_tFertDef), false);
                }
            }

            // 3. 闭包补齐：沿 adult→egg、egg→baby/adult、baby→adult 补漏（确保变种不缺项）
            for (int round = 0; round < 3; round++)
            {
                int before = s_spawnCatalog.Count;
                for (int i = 0; i < before; i++)
                {
                    SpawnCatalogRow r = s_spawnCatalog[i];
                    if (string.IsNullOrEmpty(r.Link) || s_spawnById.ContainsKey(r.Link)) continue;
                    object linkedGo = GetSpawnPrefabById(r.Link);
                    if (!IsUnityAlive(linkedGo)) continue;
                    if (r.Kind == "adult")
                        AddSpawnRow("egg", linkedGo, ReadSpawnDefTag(s_fIncubDefSpawned, linkedGo, s_tIncubDef), false);
                    else if (r.Kind == "egg")
                    {
                        if (FindSpawnDef(linkedGo, s_tBabyDef) != null)
                            AddSpawnRow("baby", linkedGo, ReadSpawnDefTag(s_fBabyDefAdult, linkedGo, s_tBabyDef), false);
                        else
                            AddSpawnRow("adult", linkedGo, ReadSpawnDefTag(s_fFertDefEgg, linkedGo, s_tFertDef), false);
                    }
                    else if (r.Kind == "baby")
                        AddSpawnRow("adult", linkedGo, ReadSpawnDefTag(s_fFertDefEgg, linkedGo, s_tFertDef), false);
                }
                if (s_spawnCatalog.Count == before) break;
            }

            // 4. 物种回溯补齐（让搜索“Hatch”或物种名能同时命中蛋/幼崽/成体）
            for (int round = 0; round < 2; round++)
            {
                bool changed = false;
                for (int i = 0; i < s_spawnCatalog.Count; i++)
                {
                    SpawnCatalogRow r = s_spawnCatalog[i];
                    if (!string.IsNullOrEmpty(r.Species) || string.IsNullOrEmpty(r.Link)) continue;
                    SpawnCatalogRow target;
                    if (s_spawnById.TryGetValue(r.Link, out target) && !string.IsNullOrEmpty(target.Species))
                    {
                        r.Species = target.Species;
                        changed = true;
                    }
                }
                if (!changed) break;
            }

            // 5. 数据磁盘：仅加入当前 DLC 模式真正可用的那一种（DatabankHelper.ID）
            string activeDbId = GetActiveDatabankId();
            object dbGo = GetSpawnPrefabById(activeDbId);
            if (!IsUnityAlive(dbGo))
            {
                string fallbackDb = string.Equals(activeDbId, "OrbitalResearchDatabank", StringComparison.OrdinalIgnoreCase)
                    ? "ResearchDatabank" : "OrbitalResearchDatabank";
                dbGo = GetSpawnPrefabById(fallbackDb);
            }
            AddSpawnRow("item", dbGo, "", true);

            s_spawnCatalog.Sort(CompareSpawnRows);
        }

        static string CmdSpawnCatalog(string arg)
        {
            if (!EnsureSpawnApi()) return "ERR no-api";
            bool force = string.Equals((arg ?? "").Trim(), "refresh", StringComparison.OrdinalIgnoreCase);
            if (force || s_spawnCatalog.Count == 0) BuildSpawnCatalog();
            StringBuilder sb = new StringBuilder();
            sb.Append("OK rows:").Append(s_spawnCatalog.Count.ToString(CultureInfo.InvariantCulture)).Append('\n');
            for (int i = 0; i < s_spawnCatalog.Count; i++)
            {
                SpawnCatalogRow r = s_spawnCatalog[i];
                string defT = r.DefaultTempC.ToString("0.#", CultureInfo.InvariantCulture);
                string cMin = float.IsNaN(r.ComfortMinC) ? "" : r.ComfortMinC.ToString("0.#", CultureInfo.InvariantCulture);
                string cMax = float.IsNaN(r.ComfortMaxC) ? "" : r.ComfortMaxC.ToString("0.#", CultureInfo.InvariantCulture);
                sb.Append(r.Kind).Append('\t').Append(r.Id).Append('\t').Append(r.Name).Append('\t')
                  .Append(r.Link).Append('\t').Append(r.Species).Append('\t')
                  .Append(defT).Append('\t').Append(cMin).Append('\t').Append(cMax).Append('\n');
            }
            return sb.ToString();
        }

        // ==================== 实时元素目录（含实测用途标签 / 相变温度 / 建议最大质量） ====================
        static readonly HashSet<string> s_foodStationIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "CookingStation", "GourmetCookingStation", "MicrobeMusher", "Deepfryer",
            "Smoker", "SpiceGrinder", "MilkPress", "IceKettle", "Dehydrator"
        };
        static readonly HashSet<string> s_solidMetalIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "Steel", "Niobium", "TempConductorSolid", "Tungsten", "DepletedUranium", "SolidMercury"
        };
        static readonly HashSet<string> s_solidFuelIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "Carbon", "Peat", "WoodLog", "PalmWood", "FabricatedWood", "RefinedCarbon",
            "EnrichedUranium", "OxyRock", "Fertilizer", "SolidMethane", "SolidHydrogen"
        };
        static readonly HashSet<string> s_solidFoodIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "Dirt", "Sucrose", "Salt", "Tallow", "Ice", "CrushedIce", "Snow"
        };
        static readonly HashSet<string> s_solidFarmIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "Dirt", "Clay", "Fertilizer", "Phosphorite", "Sulfur", "SlimeMold", "BleachStone",
            "Sand", "Ice", "Snow", "Sucrose", "Algae", "WoodLog", "Peat", "ToxicSand",
            "Mud", "ToxicMud", "Salt", "Lime", "SandStone", "SedimentaryRock", "IgneousRock", "Granite"
        };
        static readonly HashSet<string> s_solidFilterSubIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "Sand", "Regolith", "BleachStone", "OxyRock", "SlimeMold", "ToxicSand", "Mud", "ToxicMud", "Corium"
        };
        static readonly HashSet<string> s_liqWaterIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "Water", "DirtyWater", "SaltWater", "Brine", "MurkyBrine", "SugarWater"
        };
        static readonly HashSet<string> s_liqFuelOilIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "CrudeOil", "Petroleum", "Ethanol", "Naphtha", "PhytoOil", "RefinedLipid",
            "LiquidHydrogen", "LiquidOxygen", "LiquidMethane", "LiquidGunk"
        };
        static readonly HashSet<string> s_liqCoolantIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "SuperCoolant", "Water", "DirtyWater", "Brine", "SaltWater", "CrudeOil", "Petroleum",
            "Ethanol", "Naphtha", "NuclearWaste", "Mercury", "ViscoGel",
            "LiquidHydrogen", "LiquidOxygen", "LiquidMethane", "LiquidCarbonDioxide", "Chlorine"
        };
        static readonly HashSet<string> s_liqFoodFarmIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "Water", "DirtyWater", "Brine", "SaltWater", "Milk", "SugarWater",
            "Ethanol", "PhytoOil", "CrudeOil", "NaturalResin", "Resin", "Ink"
        };
        static readonly HashSet<string> s_gasBreathableIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "Oxygen", "ContaminatedOxygen"
        };
        static readonly HashSet<string> s_gasFuelPowerIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "Hydrogen", "Methane", "SourGas", "EthanolGas", "Steam", "Fallout"
        };
        static readonly HashSet<string> s_gasIndFarmIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "CarbonDioxide", "ChlorineGas", "Hydrogen", "Steam", "Oxygen", "ContaminatedOxygen",
            "EthanolGas", "SulfurGas", "PhosphorusGas"
        };

        static HashSet<string> CollectFoodRecipeElementIds()
        {
            HashSet<string> set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            try
            {
                Type tCrm = s_asmCs != null ? s_asmCs.GetType("ComplexRecipeManager", false) : null;
                if (tCrm == null) return set;
                object crm = null;
                MethodInfo mGet = tCrm.GetMethod("Get", ALL, null, Type.EmptyTypes, null);
                if (mGet != null) crm = mGet.Invoke(null, null);
                if (crm == null)
                {
                    FieldInfo fInst = tCrm.GetField("_Instance", ALL);
                    if (fInst != null) crm = fInst.GetValue(null);
                }
                if (crm == null) return set;
                FieldInfo fRecs = tCrm.GetField("recipes", ALL);
                IList recipes = fRecs != null ? (fRecs.GetValue(crm) as IList) : null;
                if (recipes == null) return set;

                PropertyInfo pTagName = s_tTag != null ? s_tTag.GetProperty("Name", ALL) : null;
                if (pTagName == null && s_asmFp != null)
                {
                    Type tt = s_asmFp.GetType("Tag", false);
                    if (tt != null) pTagName = tt.GetProperty("Name", ALL);
                }
                if (pTagName == null) return set;

                for (int i = 0; i < recipes.Count; i++)
                {
                    object r = recipes[i];
                    if (r == null) continue;
                    Type tr = r.GetType();
                    FieldInfo fFabs = tr.GetField("fabricators", ALL);
                    IList fabs = fFabs != null ? (fFabs.GetValue(r) as IList) : null;
                    if (fabs == null) continue;
                    bool isFood = false;
                    for (int f = 0; f < fabs.Count; f++)
                    {
                        object ft = fabs[f];
                        if (ft == null) continue;
                        string fn = pTagName.GetValue(ft, null) as string;
                        if (!string.IsNullOrEmpty(fn) && s_foodStationIds.Contains(fn)) { isFood = true; break; }
                    }
                    if (!isFood) continue;

                    FieldInfo fIngs = tr.GetField("ingredients", ALL);
                    IList ings = fIngs != null ? (fIngs.GetValue(r) as IList) : null;
                    if (ings == null) continue;
                    for (int j = 0; j < ings.Count; j++)
                    {
                        object ing = ings[j];
                        if (ing == null) continue;
                        Type ti = ing.GetType();
                        FieldInfo fMat = ti.GetField("material", ALL);
                        if (fMat != null)
                        {
                            object mt = fMat.GetValue(ing);
                            if (mt != null)
                            {
                                string mn = pTagName.GetValue(mt, null) as string;
                                if (!string.IsNullOrEmpty(mn)) set.Add(mn);
                            }
                        }
                        FieldInfo fPms = ti.GetField("possibleMaterials", ALL);
                        IList pms = fPms != null ? (fPms.GetValue(ing) as IList) : null;
                        if (pms != null)
                        {
                            for (int k = 0; k < pms.Count; k++)
                            {
                                object pm = pms[k];
                                if (pm == null) continue;
                                string pmn = pTagName.GetValue(pm, null) as string;
                                if (!string.IsNullOrEmpty(pmn)) set.Add(pmn);
                            }
                        }
                    }
                }
            }
            catch { }
            return set;
        }

        static string CmdElemCatalog()
        {
            if (s_fElements == null) return "ERR no-elements";
            IList elems = s_fElements.GetValue(null) as IList;
            if (elems == null || elems.Count <= 0) return "ERR empty";

            Type tElem = elems[0].GetType();
            FieldInfo fid = tElem.GetField("id", ALL);
            FieldInfo fidx = tElem.GetField("idx", ALL);
            FieldInfo fst = tElem.GetField("state", ALL);
            FieldInfo fmm = tElem.GetField("maxMass", ALL);
            FieldInfo fdefVal = tElem.GetField("defaultValues", ALL);
            FieldInfo flo = tElem.GetField("lowTemp", ALL);
            FieldInfo fhi = tElem.GetField("highTemp", ALL);
            FieldInfo floTgt = tElem.GetField("lowTempTransitionTarget", ALL);
            FieldInfo fhiTgt = tElem.GetField("highTempTransitionTarget", ALL);
            FieldInfo fMatCat = tElem.GetField("materialCategory", ALL);
            FieldInfo fOreTags = tElem.GetField("oreTags", ALL);
            FieldInfo fSubId = tElem.GetField("sublimateId", ALL);
            FieldInfo fDisabled = tElem.GetField("disabled", ALL);
            FieldInfo fnm = tElem.GetField("<name>k__BackingField", ALL);
            if (fid == null || fidx == null || fst == null || fmm == null || flo == null || fhi == null)
                return "ERR missing-field";

            PropertyInfo pTagName = null;
            if (fMatCat != null) pTagName = fMatCat.FieldType.GetProperty("Name", ALL);
            if (pTagName == null && s_asmFp != null)
            {
                Type tt = s_asmFp.GetType("Tag", false);
                if (tt != null) pTagName = tt.GetProperty("Name", ALL);
            }
            FieldInfo fDvMass = null, fDvTemp = null;
            if (fdefVal != null)
            {
                fDvMass = fdefVal.FieldType.GetField("mass", ALL);
                fDvTemp = fdefVal.FieldType.GetField("temperature", ALL);
            }

            HashSet<string> foodRecipeElems = CollectFoodRecipeElementIds();
            StringBuilder sb = new StringBuilder(16384);
            int count = 0;

            for (int i = 0; i < elems.Count; i++)
            {
                object e = elems[i];
                if (e == null) continue;
                if (fDisabled != null)
                {
                    try { if ((bool)fDisabled.GetValue(e)) continue; }
                    catch { }
                }
                int st = Convert.ToInt32(fst.GetValue(e), CultureInfo.InvariantCulture) & 3;
                if (st == 0) continue; // skip vacuum

                object idObj = fid.GetValue(e);
                int hash = Convert.ToInt32(idObj, CultureInfo.InvariantCulture);
                if (hash == 1838482828) continue; // skip Unobtanium / Neutronium
                string idName = idObj != null ? idObj.ToString() : "";

                HashSet<string> oreSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                if (fOreTags != null && pTagName != null)
                {
                    try
                    {
                        Array otArr = fOreTags.GetValue(e) as Array;
                        if (otArr != null)
                        {
                            for (int t = 0; t < otArr.Length; t++)
                            {
                                object tv = otArr.GetValue(t);
                                if (tv == null) continue;
                                string tn = pTagName.GetValue(tv, null) as string;
                                if (!string.IsNullOrEmpty(tn)) oreSet.Add(tn);
                            }
                        }
                    }
                    catch { }
                }
                if (oreSet.Contains("HideFromSpawnTool")) continue;

                int idx = Convert.ToInt32(fidx.GetValue(e), CultureInfo.InvariantCulture);
                float maxMass = Convert.ToSingle(fmm.GetValue(e), CultureInfo.InvariantCulture);
                float defMass = 0f, defTempK = 293.15f;
                if (fdefVal != null)
                {
                    try
                    {
                        object dv = fdefVal.GetValue(e);
                        if (dv != null)
                        {
                            if (fDvMass != null) defMass = Convert.ToSingle(fDvMass.GetValue(dv), CultureInfo.InvariantCulture);
                            if (fDvTemp != null) defTempK = Convert.ToSingle(fDvTemp.GetValue(dv), CultureInfo.InvariantCulture);
                        }
                    }
                    catch { }
                }
                if (st == 1)
                {
                    if (maxMass <= 0.01f) maxMass = 20f;
                    if (defMass <= 0.01f) defMass = 2f;
                }
                else
                {
                    if (defMass <= 0.01f) defMass = maxMass > 0.01f ? maxMass : 100f;
                }
                if (defTempK < 1.5f || defTempK > 9999f) defTempK = 293.15f;

                float loK = Convert.ToSingle(flo.GetValue(e), CultureInfo.InvariantCulture);
                float hiK = Convert.ToSingle(fhi.GetValue(e), CultureInfo.InvariantCulture);
                int loTgt = 0, hiTgt = 0;
                if (floTgt != null) { try { loTgt = Convert.ToInt32(floTgt.GetValue(e), CultureInfo.InvariantCulture); } catch { } }
                if (fhiTgt != null) { try { hiTgt = Convert.ToInt32(fhiTgt.GetValue(e), CultureInfo.InvariantCulture); } catch { } }
                bool hasLow = (loTgt != 0 && loK > 0.5f && loK < 9990f);
                bool hasHigh = (hiTgt != 0 && hiK > 0.5f && hiK < 9990f);

                string matCat = "";
                if (fMatCat != null && pTagName != null)
                {
                    try
                    {
                        object mco = fMatCat.GetValue(e);
                        if (mco != null) matCat = pTagName.GetValue(mco, null) as string ?? "";
                    }
                    catch { }
                }

                int subId = 0;
                if (fSubId != null) { try { subId = Convert.ToInt32(fSubId.GetValue(e), CultureInfo.InvariantCulture); } catch { } }

                List<string> uses = new List<string>();
                if (st == 3)
                {
                    if (matCat == "BuildableRaw" || matCat == "BuildableProcessed" || matCat == "ManufacturedMaterial"
                        || matCat == "Metal" || matCat == "RefinedMetal"
                        || oreSet.Contains("BuildableAny") || oreSet.Contains("Plumbable") || oreSet.Contains("Insulator")
                        || oreSet.Contains("Glasses") || oreSet.Contains("Plastic") || oreSet.Contains("BuildingWood")
                        || oreSet.Contains("PreciousRock"))
                        uses.Add("building");
                    if (matCat == "Metal" || matCat == "RefinedMetal"
                        || oreSet.Contains("Metal") || oreSet.Contains("RefinedMetal") || oreSet.Contains("Ore") || oreSet.Contains("Alloy")
                        || s_solidMetalIds.Contains(idName))
                        uses.Add("metal");
                    if (oreSet.Contains("Coal") || oreSet.Contains("CombustibleSolid") || oreSet.Contains("Oxidizer")
                        || oreSet.Contains("BuildingWood") || s_solidFuelIds.Contains(idName))
                        uses.Add("fuel");
                    if (foodRecipeElems.Contains(idName) || s_solidFoodIds.Contains(idName))
                        uses.Add("food");
                    if (matCat == "Farmable" || matCat == "Agriculture" || matCat == "Organics"
                        || oreSet.Contains("FlyingCritterEdible") || oreSet.Contains("Compostable")
                        || s_solidFarmIds.Contains(idName))
                        uses.Add("farm");
                    if (matCat == "Filter" || matCat == "Sublimating" || subId != 0 || s_solidFilterSubIds.Contains(idName))
                        uses.Add("filter_sub");
                    if (matCat == "Liquifiable" || matCat == "RareMaterials" || matCat == "ManufacturedMaterial" || matCat == "ConsumableOre"
                        || oreSet.Contains("IceOre") || oreSet.Contains("IndustrialIngredient") || oreSet.Contains("Plastic") || oreSet.Contains("Glasses"))
                        uses.Add("ice_special");
                }
                else if (st == 2)
                {
                    if (oreSet.Contains("AnyWater") || s_liqWaterIds.Contains(idName))
                        uses.Add("water");
                    if (oreSet.Contains("CombustibleLiquid") || oreSet.Contains("Oil") || oreSet.Contains("LubricatingOil")
                        || oreSet.Contains("UnrefinedOil") || oreSet.Contains("PlastifiableLiquid") || oreSet.Contains("Oxidizer")
                        || s_liqFuelOilIds.Contains(idName))
                        uses.Add("fuel_oil");
                    if (s_liqCoolantIds.Contains(idName))
                        uses.Add("coolant");
                    if (foodRecipeElems.Contains(idName) || oreSet.Contains("CritterDrinkable") || s_liqFoodFarmIds.Contains(idName))
                        uses.Add("food_farm");
                    if (oreSet.Contains("Metal") || oreSet.Contains("RefinedMetal") || oreSet.Contains("EmitsLight")
                        || (hasLow && loK >= 573.15f))
                        uses.Add("molten");
                }
                else if (st == 1)
                {
                    if (matCat == "Breathable" || s_gasBreathableIds.Contains(idName))
                        uses.Add("breathable");
                    if (oreSet.Contains("CombustibleGas") || s_gasFuelPowerIds.Contains(idName))
                        uses.Add("fuel_power");
                    if (s_gasIndFarmIds.Contains(idName))
                        uses.Add("ind_farm");
                    if (oreSet.Contains("Metal") || oreSet.Contains("RefinedMetal") || oreSet.Contains("EmitsLight")
                        || (hasLow && loK >= 573.15f))
                        uses.Add("hot_vapor");
                }

                string rawNm = fnm != null ? (fnm.GetValue(e) as string) : null;
                string disp = CleanRichText(rawNm);
                if (string.IsNullOrEmpty(disp)) disp = !string.IsNullOrEmpty(idName) ? idName : ("元素" + idx.ToString(CultureInfo.InvariantCulture));
                disp = disp.Replace('\r', ' ').Replace('\n', ' ').Replace('\t', ' ');

                sb.Append('\n')
                  .Append(idx.ToString(CultureInfo.InvariantCulture)).Append('\t')
                  .Append(hash.ToString(CultureInfo.InvariantCulture)).Append('\t')
                  .Append(idName).Append('\t')
                  .Append(st.ToString(CultureInfo.InvariantCulture)).Append('\t')
                  .Append(maxMass.ToString("0.##", CultureInfo.InvariantCulture)).Append('\t')
                  .Append(defMass.ToString("0.##", CultureInfo.InvariantCulture)).Append('\t')
                  .Append(hasLow ? (loK - 273.15f).ToString("0.#", CultureInfo.InvariantCulture) : "").Append('\t')
                  .Append(hasHigh ? (hiK - 273.15f).ToString("0.#", CultureInfo.InvariantCulture) : "").Append('\t')
                  .Append((defTempK - 273.15f).ToString("0.#", CultureInfo.InvariantCulture)).Append('\t')
                  .Append(matCat).Append('\t')
                  .Append(string.Join(",", uses.ToArray())).Append('\t')
                  .Append(disp);
                count++;
            }
            return "OK rows:" + count.ToString(CultureInfo.InvariantCulture) + sb.ToString();
        }

        // 只读诊断：报告生成 API 绑定状态与目标预制体的 CmpDef / KBatchedAnimController.sceneLayer
        static string CmdSpawnDiag(string arg)
        {
            if (!EnsureSpawnApi()) return "ERR no-api";
            string id = (arg ?? "").Trim();
            if (id.Length == 0) id = "HatchEgg";
            StringBuilder sb = new StringBuilder();
            sb.Append("OK ").Append(SanitizeProtoToken(id));
            sb.Append("|smc:").Append(s_tSmc != null ? "1" : "0");
            sb.Append("|cmpdef:").Append(s_pSmcCmpdef != null && s_fCmpdefDefs != null ? "1" : "0");
            sb.Append("|kbacLayer:").Append(s_fKbacSceneLayer != null ? "1" : "0");
            sb.Append("|wildTame:").Append(s_mWildDebugTame != null || s_mWildTame != null ? "1" : "0");
            sb.Append("|peUnits:").Append(s_pPeUnits != null ? "1" : "0");
            sb.Append("|dbId:").Append(GetActiveDatabankId());
            object go = GetSpawnPrefabById(id);
            if (!IsUnityAlive(go)) { sb.Append("|prefab:0"); return sb.ToString(); }
            sb.Append("|prefab:1");
            IList defs = GetSpawnDefs(go);
            sb.Append("|defs:").Append(defs != null ? defs.Count.ToString(CultureInfo.InvariantCulture) : "null");
            sb.Append("|incub:").Append(ReadSpawnDefTag(s_fIncubDefSpawned, go, s_tIncubDef));
            sb.Append("|baby:").Append(ReadSpawnDefTag(s_fBabyDefAdult, go, s_tBabyDef));
            sb.Append("|fert:").Append(ReadSpawnDefTag(s_fFertDefEgg, go, s_tFertDef));
            sb.Append("|species:").Append(ReadSpawnSpecies(go));
            object kbac = GetSpawnComponent(go, s_tKbac);
            if (kbac != null && s_fKbacSceneLayer != null)
            {
                try { sb.Append("|sceneLayer:").Append(s_fKbacSceneLayer.GetValue(kbac)); }
                catch { }
            }
            return sb.ToString();
        }

        static bool IsSpawnCellBlocked(int cell)
        {
            if (!IsValidGameCell(cell)) return true;
            if (IsSolidCellSafe(cell)) return true;
            // 仅拒绝固体砖 / 中子质 / 地基（允许在牧场/打印舱/喂食器/梯子/干墙前生成）
            if (s_fGridElemIdx != null && s_mGridGetElemIdx != null && s_fElements != null)
            {
                try
                {
                    object idxer = s_fGridElemIdx.GetValue(null);
                    IList elems = s_fElements.GetValue(null) as IList;
                    if (idxer != null && elems != null && elems.Count > 0)
                    {
                        ushort ei = (ushort)s_mGridGetElemIdx.Invoke(idxer, new object[] { cell });
                        if (ei < elems.Count)
                        {
                            object el = elems[ei];
                            if (el != null)
                            {
                                int state = s_fElemState != null ? Convert.ToInt32(s_fElemState.GetValue(el), CultureInfo.InvariantCulture) & 3 : 0;
                                if (state == 3) return true;
                                if (s_fElemId != null && Convert.ToInt32(s_fElemId.GetValue(el), CultureInfo.InvariantCulture) == 1838482828) return true;
                            }
                        }
                    }
                }
                catch { }
            }
            if (HasObjectInLayer(cell, s_layerFoundation)) return true;
            return false;
        }

        static int GetActiveWorldIdSafe()
        {
            if (s_fClusterMgrInst != null && s_pClusterActiveWorldId != null)
            {
                try
                {
                    object cm = s_fClusterMgrInst.GetValue(null);
                    if (cm != null)
                        return Convert.ToInt32(s_pClusterActiveWorldId.GetValue(cm, null), CultureInfo.InvariantCulture);
                }
                catch { }
            }
            return -1;
        }

        static bool TryReadCameraOriginCell(out int cell, out int worldId)
        {
            cell = -1;
            worldId = GetActiveWorldIdSafe();
            if (s_fCamCtrlInst == null || s_mGridPosToCell == null) return false;
            try
            {
                object cc = s_fCamCtrlInst.GetValue(null);
                if (!IsUnityAlive(cc)) return false;
                object pos = null;
                if (s_fCamBaseCamera != null && s_pCompTransform != null && s_mTrGetPos != null)
                {
                    object cam = s_fCamBaseCamera.GetValue(cc);
                    if (IsUnityAlive(cam))
                    {
                        object tr = s_pCompTransform.GetValue(cam, null);
                        if (tr != null) pos = s_mTrGetPos.Invoke(tr, null);
                    }
                }
                if (pos == null && s_pCamTargetPos != null)
                    pos = s_pCamTargetPos.GetValue(cc, null);
                if (pos == null) return false;
                int c = (int)s_mGridPosToCell.Invoke(null, new object[] { pos });
                if (!IsValidGameCell(c)) return false;
                cell = c;
                int cw = ReadGridWorldIdx(c);
                if (cw >= 0 && cw != 255) worldId = cw;
                return true;
            }
            catch { return false; }
        }

        static bool TryFindAnchorCellForField(FieldInfo compField, int preferWorldId, out int cell, out int worldId)
        {
            cell = -1;
            worldId = -1;
            if (compField == null || s_pCompTransform == null || s_mTrGetPos == null || s_mGridPosToCell == null) return false;
            int fallbackCell = -1, fallbackWorld = -1;
            try
            {
                object listObj = compField.GetValue(null);
                IEnumerable items = listObj as IEnumerable;
                if (items == null) return false;
                foreach (object item in items)
                {
                    if (!IsUnityAlive(item)) continue;
                    object tr = s_pCompTransform.GetValue(item, null);
                    object pos = tr != null ? s_mTrGetPos.Invoke(tr, null) : null;
                    if (pos == null) continue;
                    int c = (int)s_mGridPosToCell.Invoke(null, new object[] { pos });
                    if (!IsValidGameCell(c)) continue;
                    int wid = ReadGridWorldIdx(c);
                    if (wid < 0 || wid == 255) continue;
                    if (preferWorldId >= 0 && wid == preferWorldId)
                    {
                        cell = c;
                        worldId = wid;
                        return true;
                    }
                    if (fallbackCell < 0)
                    {
                        fallbackCell = c;
                        fallbackWorld = wid;
                    }
                }
            }
            catch { }
            if (fallbackCell >= 0)
            {
                cell = fallbackCell;
                worldId = fallbackWorld;
                return true;
            }
            return false;
        }

        static int FindNearestOpenSpawnCell(int originCell, int worldId, int maxRadius)
        {
            if (IsValidGameCell(originCell))
            {
                int ow = ReadGridWorldIdx(originCell);
                if (ow >= 0 && ow != 255 && (worldId < 0 || ow == worldId) && !IsSpawnCellBlocked(originCell))
                    return originCell;
            }
            int w = 0, h = 0;
            ReadGridDims(out w, out h);
            if (w <= 0) return -1;
            int ox = originCell % w;
            int oy = originCell / w;
            int airFallback = -1;
            for (int r = 1; r <= maxRadius; r++)
            {
                for (int dy = -r; dy <= r; dy++)
                {
                    for (int dx = -r; dx <= r; dx++)
                    {
                        if (Math.Abs(dx) != r && Math.Abs(dy) != r) continue;
                        int x = ox + dx;
                        int y = oy + dy;
                        if (x < 0 || x >= w || y < 0) continue;
                        int cand = y * w + x;
                        if (!IsValidGameCell(cand)) continue;
                        int cw = ReadGridWorldIdx(cand);
                        if (cw < 0 || cw == 255 || (worldId >= 0 && cw != worldId)) continue;
                        if (IsSpawnCellBlocked(cand)) continue;
                        // 优先选脚下有实心砖的地面格，否则保留第一个可用空格
                        int below = y > 0 ? (y - 1) * w + x : -1;
                        if (below >= 0 && IsSolidCellSafe(below)) return cand;
                        if (airFallback < 0) airFallback = cand;
                    }
                }
            }
            return airFallback;
        }

        static bool TryResolveSpawnCell(string spec, out int cell, out string err)
        {
            cell = -1;
            err = null;
            string s = (spec ?? "").Trim();
            int gridW = 0, gridC = 0;
            ReadGridDims(out gridW, out gridC);

            if (string.Equals(s, "camera", StringComparison.OrdinalIgnoreCase))
            {
                int origin, wid;
                if (!TryReadCameraOriginCell(out origin, out wid)) { err = "bad-cell"; return false; }
                int open = FindNearestOpenSpawnCell(origin, wid, 14);
                if (open < 0) { err = "blocked-cell"; return false; }
                cell = open;
                s_lastTargetCell = cell;
                return true;
            }
            if (string.Equals(s, "pod", StringComparison.OrdinalIgnoreCase))
            {
                int activeW = GetActiveWorldIdSafe();
                int origin, wid;
                if (!TryFindAnchorCellForField(s_fCompTelepads, activeW, out origin, out wid)
                    && !TryFindAnchorCellForField(s_fCompWarpReceivers, activeW, out origin, out wid)
                    && !TryFindAnchorCellForField(s_fCompRocketStations, activeW, out origin, out wid))
                { err = "no-pod"; return false; }
                int open = FindNearestOpenSpawnCell(origin, wid, 10);
                if (open < 0) { err = "blocked-cell"; return false; }
                cell = open;
                s_lastTargetCell = cell;
                return true;
            }
            if (s.Length == 0 || string.Equals(s, "selected", StringComparison.OrdinalIgnoreCase))
            {
                int sel;
                if (!TryGetSelectedCell(out sel)) { err = "no-selected-cell"; return false; }
                int sw = ReadGridWorldIdx(sel);
                if (sw < 0 || sw == 255) { err = "space-cell"; return false; }
                if (IsSpawnCellBlocked(sel)) { err = "blocked-cell"; return false; }
                cell = sel;
                s_lastTargetCell = cell;
                return true;
            }
            if (string.Equals(s, "cursor", StringComparison.OrdinalIgnoreCase))
            {
                int cur;
                if (!TryGetCursorCell(out cur)) { err = "bad-cell"; return false; }
                int cw = ReadGridWorldIdx(cur);
                if (cw < 0 || cw == 255) { err = "space-cell"; return false; }
                if (IsSpawnCellBlocked(cur))
                {
                    int near = FindNearestOpenSpawnCell(cur, cw, 3);
                    if (near < 0) { err = "blocked-cell"; return false; }
                    cur = near;
                }
                cell = cur;
                s_lastTargetCell = cell;
                return true;
            }
            if (s.IndexOf(',') > 0)
            {
                string[] xy = s.Split(',');
                int x, y;
                if (xy.Length != 2
                    || !int.TryParse(xy[0].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out x)
                    || !int.TryParse(xy[1].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out y)
                    || gridW <= 0 || x < 0 || y < 0 || x >= gridW)
                { err = "bad-cell"; return false; }
                cell = y * gridW + x;
            }
            else
            {
                if (!int.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out cell))
                { err = "bad-cell"; return false; }
            }
            if (!IsValidGameCell(cell)) { err = "bad-cell"; return false; }
            int wIdx = ReadGridWorldIdx(cell);
            if (wIdx < 0 || wIdx == 255) { err = "space-cell"; return false; }
            if (IsSpawnCellBlocked(cell)) { err = "blocked-cell"; return false; }
            s_lastTargetCell = cell;
            return true;
        }

        static object ResolveSpawnSceneLayer(object prefab, string kind)
        {
            object kbac = GetSpawnComponent(prefab, s_tKbac);
            if (kbac != null && s_fKbacSceneLayer != null)
            {
                try
                {
                    object sl = s_fKbacSceneLayer.GetValue(kbac);
                    if (sl != null)
                    {
                        int iv = Convert.ToInt32(sl, CultureInfo.InvariantCulture);
                        if (iv > 0) return sl;
                    }
                }
                catch { }
            }
            if (kind == "egg" || kind == "item")
                return s_sceneLayerOre ?? s_sceneLayerMove;
            return s_sceneLayerCreatures ?? s_sceneLayerMove;
        }

        static object LiftVector3Y(object pos, float dy)
        {
            if (pos == null || dy == 0f || s_cVec3F3 == null || s_fVec3X == null || s_fVec3Y == null || s_fVec3Z == null)
                return pos;
            try
            {
                float x = Convert.ToSingle(s_fVec3X.GetValue(pos), CultureInfo.InvariantCulture);
                float y = Convert.ToSingle(s_fVec3Y.GetValue(pos), CultureInfo.InvariantCulture);
                float z = Convert.ToSingle(s_fVec3Z.GetValue(pos), CultureInfo.InvariantCulture);
                return s_cVec3F3.Invoke(new object[] { x, y + dy, z });
            }
            catch { return pos; }
        }

        static bool TryTameSpawnedCreature(object go)
        {
            if (go == null || s_tSmc == null || s_fSmcStateMachines == null || s_tWildInst == null) return false;
            MethodInfo mTame = s_mWildDebugTame ?? s_mWildTame;
            if (mTame == null) return false;
            object smc = GetSpawnComponent(go, s_tSmc);
            if (smc == null) return false;
            try
            {
                IList sms = s_fSmcStateMachines.GetValue(smc) as IList;
                if (sms == null) return false;
                for (int i = 0; i < sms.Count; i++)
                {
                    object sm = sms[i];
                    if (sm != null && s_tWildInst.IsInstanceOfType(sm))
                    {
                        mTame.Invoke(sm, null);
                        return true;
                    }
                }
            }
            catch { }
            return false;
        }

        static string CmdSpawnEntity(string arg)
        {
            if (!EnsureSpawnApi()) return "ERR no-api";
            string[] ps = (arg ?? "").Split('|');
            string id = SanitizeProtoToken(ps[0].Trim());
            if (id.Length == 0) return "ERR args";
            if (s_spawnCatalog.Count == 0) BuildSpawnCatalog();
            SpawnCatalogRow row;
            if (!s_spawnById.TryGetValue(id, out row)) return "ERR unknown-id";

            int count = 1;
            if (ps.Length >= 3)
            {
                int n;
                if (int.TryParse(ps[2].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out n)) count = n;
            }
            bool isItem = (row.Kind == "item");
            int maxCount = isItem ? SPAWN_MAX_ITEMS_PER_CALL : SPAWN_MAX_CREATURES_PER_CALL;
            if (count < 1) count = 1;
            if (count > maxCount) count = maxCount;

            bool wantTame = false;
            if (ps.Length >= 4)
            {
                string ts = ps[3].Trim();
                wantTame = (ts == "1" || string.Equals(ts, "true", StringComparison.OrdinalIgnoreCase) || string.Equals(ts, "tame", StringComparison.OrdinalIgnoreCase));
            }
            float desiredTempK = -1f;
            if (ps.Length >= 5)
            {
                float tk;
                if (float.TryParse(ps[4].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out tk) && tk >= 1.5f && tk <= 9999f)
                    desiredTempK = tk;
            }

            int cell;
            string cellErr;
            if (!TryResolveSpawnCell(ps.Length >= 2 ? ps[1] : "selected", out cell, out cellErr))
                return "ERR " + cellErr;

            object prefab = GetSpawnPrefabById(row.Id);
            if (!IsUnityAlive(prefab)) return "ERR no-prefab";

            object layerEnum = ResolveSpawnSceneLayer(prefab, row.Kind);
            if (layerEnum == null) return "ERR no-layer";

            object pos = null;
            try { pos = s_mGridCellToPosCBC.Invoke(null, new object[] { cell, layerEnum }); }
            catch { }
            if (pos == null) return "ERR no-pos";

            // 与 SandboxSpawnerTool.Place 一致：非生物掉落物抬高 1/3 格避免卡进地板
            if (row.Kind == "egg" || row.Kind == "item")
            {
                float cellSize = 1f;
                if (s_fGridCellSize != null)
                {
                    try { cellSize = Convert.ToSingle(s_fGridCellSize.GetValue(null), CultureInfo.InvariantCulture); }
                    catch { }
                }
                pos = LiftVector3Y(pos, cellSize / 3f);
            }

            List<object> spawned = new List<object>();
            int tamedCount = 0;
            int logicalCount = 0;
            float appliedTempC = row.DefaultTempC;

            if (isItem)
            {
                try
                {
                    object go = s_mUtilKInst2.Invoke(null, new object[] { prefab, pos });
                    if (IsUnityAlive(go))
                    {
                        object pe = GetSpawnComponent(go, s_tPrimaryElem);
                        if (pe != null)
                        {
                            if (s_pPeUnits != null)
                            {
                                try { s_pPeUnits.SetValue(pe, (float)count, null); }
                                catch { }
                            }
                            if (s_pPeTemp != null)
                            {
                                try
                                {
                                    if (desiredTempK >= 1.5f)
                                    {
                                        s_pPeTemp.SetValue(pe, desiredTempK, null);
                                        appliedTempC = desiredTempK - 273.15f;
                                    }
                                    else
                                    {
                                        float curT = Convert.ToSingle(s_pPeTemp.GetValue(pe, null), CultureInfo.InvariantCulture);
                                        if (curT <= 1f) { s_pPeTemp.SetValue(pe, 293.15f, null); appliedTempC = 20f; }
                                        else appliedTempC = curT - 273.15f;
                                    }
                                }
                                catch { }
                            }
                        }
                        s_mGoSetActive.Invoke(go, new object[] { true });
                        if (desiredTempK >= 1.5f && pe != null && s_pPeTemp != null)
                        {
                            try { s_pPeTemp.SetValue(pe, desiredTempK, null); appliedTempC = desiredTempK - 273.15f; }
                            catch { }
                        }
                        spawned.Add(go);
                        logicalCount = count;
                    }
                }
                catch { }
            }
            else
            {
                for (int i = 0; i < count; i++)
                {
                    try
                    {
                        object go = s_mUtilKInst2.Invoke(null, new object[] { prefab, pos });
                        if (!IsUnityAlive(go)) continue;
                        object pe = GetSpawnComponent(go, s_tPrimaryElem);
                        if (desiredTempK >= 1.5f && pe != null && s_pPeTemp != null)
                        {
                            try { s_pPeTemp.SetValue(pe, desiredTempK, null); appliedTempC = desiredTempK - 273.15f; }
                            catch { }
                        }
                        s_mGoSetActive.Invoke(go, new object[] { true });
                        if (desiredTempK >= 1.5f && pe != null && s_pPeTemp != null)
                        {
                            try { s_pPeTemp.SetValue(pe, desiredTempK, null); appliedTempC = desiredTempK - 273.15f; }
                            catch { }
                        }
                        if (wantTame && (row.Kind == "baby" || row.Kind == "adult"))
                        {
                            if (TryTameSpawnedCreature(go)) tamedCount++;
                        }
                        spawned.Add(go);
                        logicalCount++;
                    }
                    catch { }
                }
            }
            if (spawned.Count == 0) return "ERR spawn-failed";

            UndoBatch spawnBatch = new UndoBatch
            {
                Label = "生成 " + row.Name + " ×" + logicalCount.ToString(CultureInfo.InvariantCulture)
            };
            spawnBatch.SpawnedObjects.AddRange(spawned);
            PushUndo(spawnBatch);

            int gridW = 0, gridC = 0;
            ReadGridDims(out gridW, out gridC);
            int cx = gridW > 0 ? cell % gridW : -1;
            int cy = gridW > 0 ? cell / gridW : -1;
            return string.Format(CultureInfo.InvariantCulture,
                "OK spawned:{0}|objects:{1}|cell:{2}|x:{3}|y:{4}|kind:{5}|name:{6}|tame:{7}|temp:{8:0.#}",
                logicalCount, spawned.Count, cell, cx, cy, row.Kind, row.Name, tamedCount, appliedTempC);
        }

        static string CmdSpawnUndo()
        {
            int idx = -1;
            for (int i = s_undoStack.Count - 1; i >= 0; i--)
            {
                if (s_undoStack[i].SpawnedObjects.Count > 0) { idx = i; break; }
            }
            if (idx < 0) return "ERR nothing";
            UndoBatch batch = s_undoStack[idx];
            s_undoStack.RemoveAt(idx);
            int removed = 0;
            for (int i = batch.SpawnedObjects.Count - 1; i >= 0; i--)
            {
                object go = batch.SpawnedObjects[i];
                if (!IsUnityAlive(go)) continue;
                try
                {
                    if (s_mUtilKDest1 != null) s_mUtilKDest1.Invoke(null, new object[] { go });
                    else if (s_mUnityDestroy1 != null) s_mUnityDestroy1.Invoke(null, new object[] { go });
                    removed++;
                }
                catch { }
            }
            int left = 0;
            for (int i = 0; i < s_undoStack.Count; i++)
                if (s_undoStack[i].SpawnedObjects.Count > 0) left++;
            string lbl = (batch.Label ?? "").Replace('|', '/').Replace('\r', ' ').Replace('\n', ' ').Trim();
            return string.Format(CultureInfo.InvariantCulture, "OK removed:{0}|left:{1}|label:{2}", removed, left, lbl);
        }

        static string CmdSpawnUndoState()
        {
            int n = 0;
            int last = 0;
            for (int i = 0; i < s_undoStack.Count; i++)
            {
                if (s_undoStack[i].SpawnedObjects.Count > 0)
                {
                    n++;
                    last = s_undoStack[i].SpawnedObjects.Count;
                }
            }
            return string.Format(CultureInfo.InvariantCulture, "OK count:{0}|last:{1}", n, last);
        }

        static void AddUniqueRef(List<object> list, object item)
        {
            if (list == null || item == null) return;
            for (int i = 0; i < list.Count; i++)
            {
                if (object.ReferenceEquals(list[i], item)) return;
            }
            list.Add(item);
        }

        static object GetStaticSingleton(Type type)
        {
            if (type == null) return null;
            PropertyInfo pi = type.GetProperty("Instance", ALL);
            if (pi != null)
            {
                try { return pi.GetValue(null, null); } catch { }
            }
            FieldInfo fi = type.GetField("Instance", ALL);
            if (fi != null)
            {
                try { return fi.GetValue(null); } catch { }
            }
            return null;
        }

        static MethodInfo FindSingleParamMethod(Type type, string name)
        {
            if (type == null || string.IsNullOrEmpty(name)) return null;
            MethodInfo[] methods = type.GetMethods(ALL);
            for (int i = 0; i < methods.Length; i++)
            {
                if (string.Equals(methods[i].Name, name, StringComparison.Ordinal) &&
                    methods[i].GetParameters().Length == 1)
                {
                    return methods[i];
                }
            }
            return null;
        }

        static string CmdClearDismissibleNotifications()
        {
            Type tNs = s_asmCs.GetType("NotificationScreen", false);
            Type tNm = s_asmCs.GetType("NotificationManager", false);
            Type tNotif = s_asmCs.GetType("Notification", false);
            Type tMsgNotif = s_asmCs.GetType("MessageNotification", false);
            Type tMessenger = s_asmCs.GetType("Messenger", false);

            if (tNotif == null) return "ERR no-notification-type";

            FieldInfo fiShowDismiss = tNotif.GetField("showDismissButton", ALL);
            MethodInfo miClear = tNotif.GetMethod("Clear", ALL, null, Type.EmptyTypes, null);
            if (fiShowDismiss == null || miClear == null) return "ERR no-notification-api";

            object nsInst = GetStaticSingleton(tNs);
            if (!IsUnityAlive(nsInst)) nsInst = null;

            object nmInst = GetStaticSingleton(tNm);
            if (!IsUnityAlive(nmInst)) nmInst = null;

            object messengerInst = GetStaticSingleton(tMessenger);
            if (!IsUnityAlive(messengerInst)) messengerInst = null;

            FieldInfo fiNsEntries = tNs != null ? tNs.GetField("entries", ALL) : null;
            FieldInfo fiNsNotifs = tNs != null ? tNs.GetField("notifications", ALL) : null;
            FieldInfo fiNsPending = tNs != null ? tNs.GetField("pendingNotifications", ALL) : null;
            MethodInfo miNsRemove = tNs != null ? tNs.GetMethod("RemoveNotification", ALL, null, new Type[] { tNotif }, null) : null;
            MethodInfo miNsRemovePending = tNs != null ? tNs.GetMethod("RemovePendingNotification", ALL, null, new Type[] { tNotif }, null) : null;

            FieldInfo fiNmNotifs = tNm != null ? tNm.GetField("notifications", ALL) : null;
            FieldInfo fiNmPending = tNm != null ? tNm.GetField("pendingNotifications", ALL) : null;

            FieldInfo fiMsgOnNotif = tMsgNotif != null ? tMsgNotif.GetField("message", ALL) : null;
            MethodInfo miRemoveMessage = FindSingleParamMethod(tMessenger, "RemoveMessage");

            List<object> toDismiss = new List<object>();
            int rowCount = 0;

            if (nsInst != null && fiNsEntries != null)
            {
                IList entries = fiNsEntries.GetValue(nsInst) as IList;
                if (entries != null)
                {
                    FieldInfo fiEntryNotifs = null;
                    for (int i = 0; i < entries.Count; i++)
                    {
                        object entry = entries[i];
                        if (entry == null) continue;
                        if (fiEntryNotifs == null)
                            fiEntryNotifs = entry.GetType().GetField("notifications", ALL);
                        if (fiEntryNotifs == null) continue;
                        IList entryNotifs = fiEntryNotifs.GetValue(entry) as IList;
                        if (entryNotifs == null || entryNotifs.Count == 0) continue;

                        bool rowDismissible = false;
                        for (int j = 0; j < entryNotifs.Count; j++)
                        {
                            object n = entryNotifs[j];
                            if (n == null) continue;
                            object val = fiShowDismiss.GetValue(n);
                            if (val is bool && (bool)val)
                            {
                                rowDismissible = true;
                                break;
                            }
                        }

                        if (!rowDismissible) continue;
                        rowCount++;
                        for (int j = 0; j < entryNotifs.Count; j++)
                        {
                            AddUniqueRef(toDismiss, entryNotifs[j]);
                        }
                    }
                }
            }

            IList nsNotifs = (nsInst != null && fiNsNotifs != null) ? (fiNsNotifs.GetValue(nsInst) as IList) : null;
            IList nsPending = (nsInst != null && fiNsPending != null) ? (fiNsPending.GetValue(nsInst) as IList) : null;
            IList nmNotifs = (nmInst != null && fiNmNotifs != null) ? (fiNmNotifs.GetValue(nmInst) as IList) : null;
            IList nmPending = (nmInst != null && fiNmPending != null) ? (fiNmPending.GetValue(nmInst) as IList) : null;

            IList[] scanLists = new IList[] { nsNotifs, nsPending, nmNotifs, nmPending };
            for (int li = 0; li < scanLists.Length; li++)
            {
                IList list = scanLists[li];
                if (list == null) continue;
                for (int i = 0; i < list.Count; i++)
                {
                    object n = list[i];
                    if (n == null) continue;
                    object val = fiShowDismiss.GetValue(n);
                    if (val is bool && (bool)val)
                        AddUniqueRef(toDismiss, n);
                }
            }

            int cleared = 0;
            for (int i = toDismiss.Count - 1; i >= 0; i--)
            {
                object n = toDismiss[i];
                if (n == null) continue;
                try
                {
                    if (tMsgNotif != null && fiMsgOnNotif != null && tMsgNotif.IsInstanceOfType(n))
                    {
                        object msg = fiMsgOnNotif.GetValue(n);
                        if (msg != null && messengerInst != null && miRemoveMessage != null)
                        {
                            try { miRemoveMessage.Invoke(messengerInst, new object[] { msg }); } catch { }
                        }
                    }

                    miClear.Invoke(n, null);

                    if (nsInst != null && miNsRemove != null && nsNotifs != null && nsNotifs.Contains(n))
                    {
                        try { miNsRemove.Invoke(nsInst, new object[] { n }); } catch { }
                    }
                    if (nsInst != null && miNsRemovePending != null && nsPending != null && nsPending.Contains(n))
                    {
                        try { miNsRemovePending.Invoke(nsInst, new object[] { n }); } catch { }
                    }
                    cleared++;
                }
                catch { }
            }

            return string.Format(CultureInfo.InvariantCulture, "OK cleared:{0}|rows:{1}", cleared, rowCount);
        }

        static string CmdSaveInfo()
        {
            try { if (!InitInSaveReflection()) { } } catch { }
            string savePath = "";
            string baseName = "";
            string colonyGuid = "";

            try
            {
                if (s_mSaveGetPath != null)
                {
                    object target = null;
                    if (!s_mSaveGetPath.IsStatic && s_pSaveLoaderInst != null)
                        target = s_pSaveLoaderInst.GetValue(null, null);
                    if (s_mSaveGetPath.IsStatic || target != null)
                    {
                        string sp = s_mSaveGetPath.Invoke(target, null) as string;
                        if (!string.IsNullOrEmpty(sp)) savePath = sp.Trim();
                    }
                }
            }
            catch { }

            try
            {
                if (s_fSaveGameInstance != null)
                {
                    object sg = s_fSaveGameInstance.GetValue(null);
                    if (sg != null)
                    {
                        string bn = ReadMemberStr(sg, "BaseName");
                        if (!string.IsNullOrEmpty(bn)) baseName = bn.Trim();
                    }
                }
            }
            catch { }

            try
            {
                if (s_pSaveLoaderInst != null)
                {
                    object sl = s_pSaveLoaderInst.GetValue(null, null);
                    if (sl != null)
                    {
                        object gi = ReadMemberObj(sl, "GameInfo");
                        if (gi != null)
                        {
                            object gv = ReadMemberObj(gi, "colonyGuid");
                            if (gv != null)
                            {
                                string gs = gv.ToString().Trim();
                                if (!string.IsNullOrEmpty(gs) && gs != Guid.Empty.ToString())
                                    colonyGuid = gs;
                            }
                            if (string.IsNullOrEmpty(baseName))
                            {
                                string gbn = ReadMemberStr(gi, "baseName");
                                if (!string.IsNullOrEmpty(gbn)) baseName = gbn.Trim();
                            }
                        }
                    }
                }
            }
            catch { }

            if (string.IsNullOrEmpty(baseName) && !string.IsNullOrEmpty(savePath))
            {
                try { baseName = Path.GetFileNameWithoutExtension(savePath); } catch { }
            }
            if (string.IsNullOrEmpty(savePath) && string.IsNullOrEmpty(baseName) && string.IsNullOrEmpty(colonyGuid))
                return "ERR not-in-save";

            string key;
            if (!string.IsNullOrEmpty(colonyGuid))
            {
                key = "guid_" + colonyGuid.Replace("-", "").ToLowerInvariant();
            }
            else if (!string.IsNullOrEmpty(savePath))
            {
                key = "path_" + ShortStableHash8(savePath.ToLowerInvariant());
            }
            else
            {
                key = "name_" + ShortStableHash8(baseName.ToLowerInvariant());
            }

            string b64Name = Convert.ToBase64String(Encoding.UTF8.GetBytes(baseName ?? ""));
            string b64Path = Convert.ToBase64String(Encoding.UTF8.GetBytes(savePath ?? ""));
            return "OK saveinfo|key:" + key + "|name:" + b64Name + "|path:" + b64Path + "|guid:" + (colonyGuid ?? "");
        }

        static string ShortStableHash8(string text)
        {
            uint h = 2166136261u;
            byte[] data = Encoding.UTF8.GetBytes(text ?? "");
            for (int i = 0; i < data.Length; i++)
            {
                h ^= data[i];
                h *= 16777619u;
            }
            return h.ToString("x8", CultureInfo.InvariantCulture);
        }

        static string CmdSavePath()
        {
            if (s_mSaveGetPath == null) return "ERR no-saveloader";
            object target = null;
            if (!s_mSaveGetPath.IsStatic)
            {
                if (s_pSaveLoaderInst == null) return "ERR no-inst-prop";
                target = s_pSaveLoaderInst.GetValue(null, null);
                if (target == null) return "ERR no-inst";
            }
            string p = s_mSaveGetPath.Invoke(target, null) as string;
            if (string.IsNullOrEmpty(p)) return "ERR empty";
            return "OK " + p;
        }

        // ==================== Worker Catalog Export (Main Menu OR In-Save, Read-Only) ====================

        static string ExportWorkerDataCatalog(string outPath)
        {
            if (string.IsNullOrEmpty(outPath)) return "ERR bad-outpath";
            try
            {
                string dummy;
                if (!InitReflection(out dummy)) return "ERR " + dummy;
                StringBuilder sb = new StringBuilder(16384);

                IList elems = s_fElements != null ? (s_fElements.GetValue(null) as IList) : null;
                if (elems != null && elems.Count > 0)
                {
                    Type te = elems[0].GetType();
                    FieldInfo fId = te.GetField("id", ALL);
                    FieldInfo fName = te.GetField("<name>k__BackingField", ALL);
                    FieldInfo fSubst = te.GetField("substance", ALL);
                    FieldInfo fUiCol = null, fCol = null, fR = null, fG = null, fB = null;
                    for (int i = 0; i < elems.Count; i++)
                    {
                        object el = elems[i];
                        if (el == null) continue;
                        object idObj = fId != null ? fId.GetValue(el) : null;
                        int idHash = idObj != null ? Convert.ToInt32(idObj) : 0;
                        string idStr = idObj != null ? idObj.ToString() : "";
                        string nm = CleanRichText(fName != null ? (fName.GetValue(el) as string) : "")
                            .Replace('\t', ' ').Replace('\r', ' ').Replace('\n', ' ');
                        byte rr = 120, gg = 120, bb = 120;
                        object sub = fSubst != null ? fSubst.GetValue(el) : null;
                        if (sub != null)
                        {
                            if (fUiCol == null)
                            {
                                fUiCol = sub.GetType().GetField("uiColour", ALL);
                                fCol = sub.GetType().GetField("colour", ALL);
                            }
                            object c32 = fUiCol != null ? fUiCol.GetValue(sub) : null;
                            if (c32 == null && fCol != null) c32 = fCol.GetValue(sub);
                            if (c32 != null)
                            {
                                if (fR == null)
                                {
                                    Type tc = c32.GetType();
                                    fR = tc.GetField("r", ALL);
                                    fG = tc.GetField("g", ALL);
                                    fB = tc.GetField("b", ALL);
                                }
                                rr = (byte)fR.GetValue(c32);
                                gg = (byte)fG.GetValue(c32);
                                bb = (byte)fB.GetValue(c32);
                            }
                        }
                        sb.Append("E\t").Append(idHash).Append('\t').Append(idStr).Append('\t')
                          .Append(rr).Append('\t').Append(gg).Append('\t').Append(bb).Append('\t').Append(nm).Append('\n');
                    }
                }

                object gcfg = Activator.CreateInstance(s_tGeyserGenericConfig);
                IList configs = s_mGeyserGenConfigs != null ? (s_mGeyserGenConfigs.Invoke(gcfg, null) as IList) : null;
                if (configs != null)
                {
                    for (int i = 0; i < configs.Count; i++)
                    {
                        object p = configs[i];
                        Type tp = p.GetType();
                        bool isGeneric = (bool)tp.GetField("isGenericGeyser", ALL).GetValue(p);
                        object gt = tp.GetField("geyserType", ALL).GetValue(p);
                        if (gt == null) continue;
                        Type tgt = gt.GetType();

                        string prefabId = tp.GetField("id", ALL).GetValue(p) as string ?? "";
                        string rawId = tgt.GetField("id", ALL).GetValue(gt) as string ?? "";
                        int elemHash = Convert.ToInt32(tgt.GetField("element", ALL).GetValue(gt));
                        int shapeVal = Convert.ToInt32(tgt.GetField("shape", ALL).GetValue(gt));
                        float temp = (float)tgt.GetField("temperature", ALL).GetValue(gt);
                        float minR = (float)tgt.GetField("minRatePerCycle", ALL).GetValue(gt);
                        float maxR = (float)tgt.GetField("maxRatePerCycle", ALL).GetValue(gt);
                        float maxP = (float)tgt.GetField("maxPressure", ALL).GetValue(gt);
                        float minIL = (float)tgt.GetField("minIterationLength", ALL).GetValue(gt);
                        float maxIL = (float)tgt.GetField("maxIterationLength", ALL).GetValue(gt);
                        float minIP = (float)tgt.GetField("minIterationPercent", ALL).GetValue(gt);
                        float maxIP = (float)tgt.GetField("maxIterationPercent", ALL).GetValue(gt);
                        float minYL = (float)tgt.GetField("minYearLength", ALL).GetValue(gt);
                        float maxYL = (float)tgt.GetField("maxYearLength", ALL).GetValue(gt);
                        float minYP = (float)tgt.GetField("minYearPercent", ALL).GetValue(gt);
                        float maxYP = (float)tgt.GetField("maxYearPercent", ALL).GetValue(gt);
                        float gTemp = (float)tgt.GetField("geyserTemperature", ALL).GetValue(gt);
                        MethodInfo mReq = tgt.GetMethod("GetRequiredDlcIds", ALL);
                        MethodInfo mForb = tgt.GetMethod("GetForbiddenDlcIds", ALL);
                        string[] reqDlc = mReq != null ? (mReq.Invoke(gt, null) as string[]) : null;
                        string[] forbDlc = mForb != null ? (mForb.Invoke(gt, null) as string[]) : null;
                        object skObj = tp.GetField("nameStringKey", ALL).GetValue(p);
                        string nameKey = skObj != null ? (skObj.GetType().GetField("String", ALL).GetValue(skObj) as string) : null;
                        string locName = CleanRichText(TryGetString(nameKey) ?? "").Replace('\t', ' ').Replace('\r', ' ').Replace('\n', ' ');

                        sb.Append("G\t").Append(prefabId).Append('\t').Append(rawId).Append('\t')
                          .Append(elemHash).Append('\t').Append(shapeVal).Append('\t')
                          .Append(temp.ToString("R", CultureInfo.InvariantCulture)).Append('\t')
                          .Append(minR.ToString("R", CultureInfo.InvariantCulture)).Append('\t')
                          .Append(maxR.ToString("R", CultureInfo.InvariantCulture)).Append('\t')
                          .Append(maxP.ToString("R", CultureInfo.InvariantCulture)).Append('\t')
                          .Append(minIL.ToString("R", CultureInfo.InvariantCulture)).Append('\t')
                          .Append(maxIL.ToString("R", CultureInfo.InvariantCulture)).Append('\t')
                          .Append(minIP.ToString("R", CultureInfo.InvariantCulture)).Append('\t')
                          .Append(maxIP.ToString("R", CultureInfo.InvariantCulture)).Append('\t')
                          .Append(minYL.ToString("R", CultureInfo.InvariantCulture)).Append('\t')
                          .Append(maxYL.ToString("R", CultureInfo.InvariantCulture)).Append('\t')
                          .Append(minYP.ToString("R", CultureInfo.InvariantCulture)).Append('\t')
                          .Append(maxYP.ToString("R", CultureInfo.InvariantCulture)).Append('\t')
                          .Append(gTemp.ToString("R", CultureInfo.InvariantCulture)).Append('\t')
                          .Append(reqDlc != null ? string.Join(",", reqDlc) : "").Append('\t')
                          .Append(forbDlc != null ? string.Join(",", forbDlc) : "").Append('\t')
                          .Append(isGeneric ? "1" : "0").Append('\t')
                          .Append(locName).Append('\n');
                    }
                }

                string dir = Path.GetDirectoryName(outPath);
                if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                    Directory.CreateDirectory(dir);
                string tmp = outPath + ".tmp";
                File.WriteAllText(tmp, sb.ToString(), new UTF8Encoding(false));
                if (File.Exists(outPath)) File.Delete(outPath);
                File.Move(tmp, outPath);
                return "OK catalog-written";
            }
            catch (Exception ex)
            {
                return "ERR exc:" + SanitizeSingleLine(ex.Message);
            }
        }

        // ==================== In-Save Geyser / Volcano Editor ====================

        static List<object> CollectAllLiveGeysers()
        {
            List<object> list = new List<object>();
            HashSet<int> seenIds = new HashSet<int>();
            if (s_fCompGeysers != null)
            {
                try
                {
                    object gComp = s_fCompGeysers.GetValue(null);
                    if (gComp != null)
                    {
                        Type gt = gComp.GetType();
                        PropertyInfo piItems = gt.GetProperty("Items", ALL);
                        if (piItems != null)
                        {
                            IList items = piItems.GetValue(gComp, null) as IList;
                            if (items != null)
                            {
                                for (int i = 0; i < items.Count; i++)
                                {
                                    object g = items[i];
                                    if (g != null && seenIds.Add(GetUnityInstanceId(g))) list.Add(g);
                                }
                            }
                        }
                        else
                        {
                            MethodInfo mWorldIds = gt.GetMethod("GetWorldsIds", ALL, null, Type.EmptyTypes, null)
                                ?? gt.GetMethod("GetWorldIds", ALL, null, Type.EmptyTypes, null);
                            MethodInfo mGetItems = gt.GetMethod("GetItems", ALL, null, new Type[] { typeof(int) }, null);
                            if (mWorldIds != null && mGetItems != null)
                            {
                                IEnumerable wids = mWorldIds.Invoke(gComp, null) as IEnumerable;
                                if (wids != null)
                                {
                                    foreach (object widObj in wids)
                                    {
                                        IList items = mGetItems.Invoke(gComp, new object[] { widObj }) as IList;
                                        if (items == null) continue;
                                        for (int i = 0; i < items.Count; i++)
                                        {
                                            object g = items[i];
                                            if (g != null && seenIds.Add(GetUnityInstanceId(g))) list.Add(g);
                                        }
                                    }
                                }
                            }
                        }
                    }
                }
                catch { }
            }
            if (s_mUnityFindObjects != null && s_tGeyser != null)
            {
                try
                {
                    Array found = s_mUnityFindObjects.Invoke(null, new object[] { s_tGeyser }) as Array;
                    if (found != null)
                    {
                        for (int i = 0; i < found.Length; i++)
                        {
                            object g = found.GetValue(i);
                            if (g != null && seenIds.Add(GetUnityInstanceId(g))) list.Add(g);
                        }
                    }
                }
                catch { }
            }
            return list;
        }

        static object FindGeyserByInstId(int instId)
        {
            List<object> all = CollectAllLiveGeysers();
            for (int i = 0; i < all.Count; i++)
            {
                if (GetUnityInstanceId(all[i]) == instId) return all[i];
            }
            return null;
        }

        static float ClampRollSafe(float v)
        {
            if (float.IsNaN(v) || float.IsInfinity(v)) return 0.5f;
            if (v < 0f) return 0f;
            if (v > 1f) return 1f;
            return v;
        }

        static void ClearGeyserMemoizers(object geyser)
        {
            if (geyser == null || s_geyserMemoizerFields == null) return;
            for (int i = 0; i < s_geyserMemoizerFields.Count; i++)
            {
                try
                {
                    object mem = s_geyserMemoizerFields[i].GetValue(geyser);
                    if (mem != null)
                    {
                        MethodInfo mClear = mem.GetType().GetMethod("Clear", ALL, null, Type.EmptyTypes, null);
                        if (mClear != null) mClear.Invoke(mem, null);
                    }
                }
                catch { }
            }
            if (s_mKMonoTrigger != null)
            {
                try { s_mKMonoTrigger.Invoke(geyser, new object[] { 1980521255, null }); } catch { }
            }
        }

        static string GetWorldDisplayNameSafe(int worldId, out int offX, out int offY)
        {
            offX = 0;
            offY = 0;
            string name = "小行星 #" + worldId;
            try
            {
                object cm = s_fClusterMgrInst != null ? s_fClusterMgrInst.GetValue(null) : null;
                if (cm != null && s_mClusterGetWorld != null)
                {
                    object wc = s_mClusterGetWorld.Invoke(cm, new object[] { worldId });
                    if (wc != null)
                    {
                        string resolved = null;
                        if (s_tClusterGridEntity != null && s_pCgeName != null && s_mGetComponent != null)
                        {
                            try
                            {
                                object cge = s_mGetComponent.Invoke(wc, new object[] { s_tClusterGridEntity });
                                if (cge != null)
                                    resolved = CleanRichText(s_pCgeName.GetValue(cge, null) as string);
                            }
                            catch { }
                        }
                        if (string.IsNullOrEmpty(resolved) && s_fWorldOverrideName != null)
                        {
                            string ov = s_fWorldOverrideName.GetValue(wc) as string;
                            if (!string.IsNullOrEmpty(ov))
                                resolved = CleanRichText(TryGetString(ov) ?? ov);
                        }
                        if (string.IsNullOrEmpty(resolved) && s_fWorldName != null)
                        {
                            string wn = s_fWorldName.GetValue(wc) as string;
                            if (!string.IsNullOrEmpty(wn))
                                resolved = CleanRichText(TryGetString(wn) ?? wn);
                        }
                        if (!string.IsNullOrEmpty(resolved)) name = resolved;

                        if (s_mWorldGetOffset != null)
                        {
                            object wo = s_mWorldGetOffset.Invoke(wc, null);
                            if (wo != null && s_fV2ix != null && s_fV2iy != null)
                            {
                                offX = (int)s_fV2ix.GetValue(wo);
                                offY = (int)s_fV2iy.GetValue(wo);
                            }
                        }
                    }
                }
            }
            catch { }
            return name.Replace('\t', ' ').Replace('\r', ' ').Replace('\n', ' ');
        }

        static void MarkStudyableStudied(object studyable)
        {
            if (studyable == null || s_fStudyStudied == null) return;
            try
            {
                s_fStudyStudied.SetValue(studyable, true);
                if (s_fStudyMarked != null) s_fStudyMarked.SetValue(studyable, false);
                if (s_mStudyCancel != null) { try { s_mStudyCancel.Invoke(studyable, null); } catch { } }
                if (s_mStudyRefresh != null) { try { s_mStudyRefresh.Invoke(studyable, null); } catch { } }
                if (s_mStudyTrigger != null) { try { s_mStudyTrigger.Invoke(studyable, new object[] { -1436775550, null }); } catch { } }
            }
            catch { }
        }

        static string CmdGeyserList()
        {
            if (s_tGeyser == null || s_fGeyserConfig == null) return "ERR no-geyser-type";
            List<object> list = CollectAllLiveGeysers();
            CachedGeyserPool pool = GetOrBuildGeyserPool("");
            StringBuilder sb = new StringBuilder();
            int validCount = 0;
            StringBuilder rows = new StringBuilder();

            for (int i = 0; i < list.Count; i++)
            {
                object g = list[i];
                try
                {
                    int instId = GetUnityInstanceId(g);
                    object cfg = s_fGeyserConfig.GetValue(g);
                    if (cfg == null) continue;
                    object gt = s_mGicGetType != null ? s_mGicGetType.Invoke(cfg, null) : null;
                    if (gt == null) continue;

                    string rawId = s_fGtId != null ? (s_fGtId.GetValue(gt) as string ?? "") : "";
                    string prefabId = "";
                    try
                    {
                        object kpid = s_tKPrefabId != null ? s_mGetComponent.Invoke(g, new object[] { s_tKPrefabId }) : null;
                        object tag = (kpid != null && s_fPrefabTag != null) ? s_fPrefabTag.GetValue(kpid) : null;
                        prefabId = (tag != null && s_pTagName != null) ? (s_pTagName.GetValue(tag, null) as string ?? "") : "";
                    }
                    catch { }
                    if (string.IsNullOrEmpty(prefabId)) prefabId = "GeyserGeneric_" + rawId;

                    string cat = ClassifyPoi(prefabId) ?? ClassifyPoi("GeyserGeneric_" + rawId) ?? "water_geyser";
                    string disp = "";
                    try
                    {
                        object ks = s_tKSelectable != null ? s_mGetComponent.Invoke(g, new object[] { s_tKSelectable }) : null;
                        if (ks != null && s_mKSelectGetName != null)
                            disp = CleanRichText(s_mKSelectGetName.Invoke(ks, null) as string);
                    }
                    catch { }
                    if (string.IsNullOrEmpty(disp) && pool != null)
                    {
                        GeyserPoolEntry pe;
                        if (pool.AllByPrefab.TryGetValue(prefabId, out pe) && !string.IsNullOrEmpty(pe.LocalizedName))
                            disp = pe.LocalizedName;
                        else if (pool.AllByRaw.TryGetValue(rawId, out pe) && !string.IsNullOrEmpty(pe.LocalizedName))
                            disp = pe.LocalizedName;
                    }
                    if (string.IsNullOrEmpty(disp)) disp = prefabId;
                    disp = disp.Replace('\t', ' ').Replace('\r', ' ').Replace('\n', ' ');

                    int worldId = 0;
                    if (s_mGetMyWorldId != null)
                        try { worldId = (int)s_mGetMyWorldId.Invoke(null, new object[] { g }); } catch { }
                    int offX, offY;
                    string worldName = GetWorldDisplayNameSafe(worldId, out offX, out offY);

                    int lx = 0, ly = 0;
                    try
                    {
                        object tr = s_pCompTransform != null ? s_pCompTransform.GetValue(g, null) : null;
                        object pos = (tr != null && s_mTrGetPos != null) ? s_mTrGetPos.Invoke(tr, null) : null;
                        if (pos != null && s_mGridPosToCell != null && s_fGridW != null)
                        {
                            int cell = (int)s_mGridPosToCell.Invoke(null, new object[] { pos });
                            int gw = (int)s_fGridW.GetValue(null);
                            if (cell >= 0 && gw > 0)
                            {
                                lx = (cell % gw) - offX;
                                ly = (cell / gw) - offY;
                            }
                        }
                    }
                    catch { }

                    bool studied = false;
                    object stComp = s_fGeyserStudyable != null ? s_fGeyserStudyable.GetValue(g) : null;
                    if (stComp != null && s_fStudyStudied != null)
                    {
                        object sv = s_fStudyStudied.GetValue(stComp);
                        if (sv is bool) studied = (bool)sv;
                    }

                    float avgKgS = (float)s_mGicGetAvg.Invoke(cfg, null);
                    float emitKgS = (float)s_mGicGetEmit.Invoke(cfg, null);
                    float tempK = (float)s_mGicGetTemp.Invoke(cfg, null);
                    float onSec = (float)s_mGicGetOnDur.Invoke(cfg, null);
                    float iterSec = (float)s_mGicGetIterLen.Invoke(cfg, null);
                    float yOnSec = (float)s_mGicGetYearOnDur.Invoke(cfg, null);
                    float yLenSec = (float)s_mGicGetYearLen.Invoke(cfg, null);

                    float pMin = 0f, pMax = 1f;
                    try
                    {
                        object gc = s_tGeyserCfg != null ? s_mGetComponent.Invoke(g, new object[] { s_tGeyserCfg }) : null;
                        if (gc != null && s_fGcPresetMin != null && s_fGcPresetMax != null)
                        {
                            pMin = (float)s_fGcPresetMin.GetValue(gc);
                            pMax = (float)s_fGcPresetMax.GetValue(gc);
                        }
                    }
                    catch { }

                    float pct = ComputeAnalyticalPercentile(gt, avgKgS, pMin, pMax);
                    byte grade = pct >= 85f ? (byte)1 : (pct >= 65f ? (byte)2 : (pct >= 35f ? (byte)3 : (byte)4));

                    float rRate = (float)s_fGicRateRoll.GetValue(cfg);
                    float rIterLen = (float)s_fGicIterLenRoll.GetValue(cfg);
                    float rIterPct = (float)s_fGicIterPctRoll.GetValue(cfg);
                    float rYearLen = (float)s_fGicYearLenRoll.GetValue(cfg);
                    float rYearPct = (float)s_fGicYearPctRoll.GetValue(cfg);

                    float minRate = s_fGtMinRate != null ? (float)s_fGtMinRate.GetValue(gt) : 0f;
                    float maxRate = s_fGtMaxRate != null ? (float)s_fGtMaxRate.GetValue(gt) : 0f;
                    float minYp = s_fGtMinYearPct != null ? (float)s_fGtMinYearPct.GetValue(gt) : 0f;
                    float maxYp = s_fGtMaxYearPct != null ? (float)s_fGtMaxYearPct.GetValue(gt) : 1f;
                    float loR = minRate + (maxRate - minRate) * pMin;
                    float hiR = minRate + (maxRate - minRate) * pMax;
                    float loYp = minYp + (maxYp - minYp) * pMin;
                    float hiYp = minYp + (maxYp - minYp) * pMax;
                    float minAvgGps = (loR / 600f) * loYp * 1000f;
                    float maxAvgGps = (hiR / 600f) * hiYp * 1000f;
                    float minIl = s_fGtMinIterLen != null ? (float)s_fGtMinIterLen.GetValue(gt) : 60f;
                    float maxIl = s_fGtMaxIterLen != null ? (float)s_fGtMaxIterLen.GetValue(gt) : 1140f;
                    float minIp = s_fGtMinIterPct != null ? (float)s_fGtMinIterPct.GetValue(gt) : 0.1f;
                    float maxIp = s_fGtMaxIterPct != null ? (float)s_fGtMaxIterPct.GetValue(gt) : 0.9f;
                    float minYl = s_fGtMinYearLen != null ? (float)s_fGtMinYearLen.GetValue(gt) : 15000f;
                    float maxYl = s_fGtMaxYearLen != null ? (float)s_fGtMaxYearLen.GetValue(gt) : 135000f;

                    rows.Append('\n')
                        .Append(instId).Append('\t')
                        .Append(worldId).Append('\t')
                        .Append(worldName).Append('\t')
                        .Append(lx).Append('\t')
                        .Append(ly).Append('\t')
                        .Append(prefabId).Append('\t')
                        .Append(rawId).Append('\t')
                        .Append(cat).Append('\t')
                        .Append(disp).Append('\t')
                        .Append(studied ? 1 : 0).Append('\t')
                        .Append((avgKgS * 1000f).ToString("0.###", CultureInfo.InvariantCulture)).Append('\t')
                        .Append((emitKgS * 1000f).ToString("0.###", CultureInfo.InvariantCulture)).Append('\t')
                        .Append((tempK - 273.15f).ToString("0.##", CultureInfo.InvariantCulture)).Append('\t')
                        .Append(onSec.ToString("0.#", CultureInfo.InvariantCulture)).Append('\t')
                        .Append(Math.Max(0f, iterSec - onSec).ToString("0.#", CultureInfo.InvariantCulture)).Append('\t')
                        .Append((yOnSec / 600f).ToString("0.##", CultureInfo.InvariantCulture)).Append('\t')
                        .Append(Math.Max(0f, (yLenSec - yOnSec) / 600f).ToString("0.##", CultureInfo.InvariantCulture)).Append('\t')
                        .Append(grade).Append('\t')
                        .Append(pct.ToString("0.#", CultureInfo.InvariantCulture)).Append('\t')
                        .Append(rRate.ToString("0.#####", CultureInfo.InvariantCulture)).Append('\t')
                        .Append(rIterLen.ToString("0.#####", CultureInfo.InvariantCulture)).Append('\t')
                        .Append(rIterPct.ToString("0.#####", CultureInfo.InvariantCulture)).Append('\t')
                        .Append(rYearLen.ToString("0.#####", CultureInfo.InvariantCulture)).Append('\t')
                        .Append(rYearPct.ToString("0.#####", CultureInfo.InvariantCulture)).Append('\t')
                        .Append(minAvgGps.ToString("0.##", CultureInfo.InvariantCulture)).Append('\t')
                        .Append(maxAvgGps.ToString("0.##", CultureInfo.InvariantCulture)).Append('\t')
                        .Append(loR.ToString("0.##", CultureInfo.InvariantCulture)).Append('\t')
                        .Append(hiR.ToString("0.##", CultureInfo.InvariantCulture)).Append('\t')
                        .Append(loYp.ToString("0.####", CultureInfo.InvariantCulture)).Append('\t')
                        .Append(hiYp.ToString("0.####", CultureInfo.InvariantCulture)).Append('\t')
                        .Append(minIp.ToString("0.####", CultureInfo.InvariantCulture)).Append('\t')
                        .Append(maxIp.ToString("0.####", CultureInfo.InvariantCulture)).Append('\t')
                        .Append(minIl.ToString("0.##", CultureInfo.InvariantCulture)).Append('\t')
                        .Append(maxIl.ToString("0.##", CultureInfo.InvariantCulture)).Append('\t')
                        .Append(minYl.ToString("0.##", CultureInfo.InvariantCulture)).Append('\t')
                        .Append(maxYl.ToString("0.##", CultureInfo.InvariantCulture));
                    validCount++;
                }
                catch { }
            }

            sb.Append("OK geysers:").Append(validCount).Append(rows.ToString());
            return sb.ToString();
        }

        static string CmdGeyserCatalog()
        {
            if (s_tGeyserGenericConfig == null || s_mGeyserGenConfigs == null) return "ERR no-geyser-cfg";
            object gcfg = Activator.CreateInstance(s_tGeyserGenericConfig);
            IList configs = s_mGeyserGenConfigs.Invoke(gcfg, null) as IList;
            if (configs == null) return "ERR empty-configs";

            StringBuilder rows = new StringBuilder();
            int count = 0;
            HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            for (int i = 0; i < configs.Count; i++)
            {
                object p = configs[i];
                Type tp = p.GetType();
                string prefabId = tp.GetField("id", ALL).GetValue(p) as string ?? "";
                if (string.IsNullOrEmpty(prefabId) || !seen.Add(prefabId)) continue;
                object gt = tp.GetField("geyserType", ALL).GetValue(p);
                if (gt == null) continue;

                // Ensure this prefab actually exists in Assets (filters inactive DLC prefabs cleanly)
                if (s_mAssetsGetPrefab != null && s_cTagStr != null)
                {
                    object tag = s_cTagStr.Invoke(new object[] { prefabId });
                    if (s_mAssetsGetPrefab.Invoke(null, new object[] { tag }) == null) continue;
                }

                Type tgt = gt.GetType();
                string rawId = tgt.GetField("id", ALL).GetValue(gt) as string ?? "";
                float tempK = (float)tgt.GetField("temperature", ALL).GetValue(gt);
                float minRate = (float)tgt.GetField("minRatePerCycle", ALL).GetValue(gt);
                float maxRate = (float)tgt.GetField("maxRatePerCycle", ALL).GetValue(gt);
                float minYp = (float)tgt.GetField("minYearPercent", ALL).GetValue(gt);
                float maxYp = (float)tgt.GetField("maxYearPercent", ALL).GetValue(gt);
                float minAvgGps = (minRate / 600f) * minYp * 1000f;
                float maxAvgGps = (maxRate / 600f) * maxYp * 1000f;

                object skObj = tp.GetField("nameStringKey", ALL).GetValue(p);
                string nameKey = skObj != null ? (skObj.GetType().GetField("String", ALL).GetValue(skObj) as string) : null;
                string loc = CleanRichText(TryGetString(nameKey) ?? "");
                if (string.IsNullOrEmpty(loc)) loc = prefabId;
                loc = loc.Replace('\t', ' ').Replace('\r', ' ').Replace('\n', ' ');

                string cat = ClassifyPoi(prefabId) ?? ClassifyPoi("GeyserGeneric_" + rawId) ?? "water_geyser";
                rows.Append('\n')
                    .Append(prefabId).Append('\t')
                    .Append(rawId).Append('\t')
                    .Append(cat).Append('\t')
                    .Append(loc).Append('\t')
                    .Append((tempK - 273.15f).ToString("0.#", CultureInfo.InvariantCulture)).Append('\t')
                    .Append(minAvgGps.ToString("0.##", CultureInfo.InvariantCulture)).Append('\t')
                    .Append(maxAvgGps.ToString("0.##", CultureInfo.InvariantCulture));
                count++;
            }

            return "OK catalog:" + count + rows.ToString();
        }

        static string CmdGeyserSet(string arg)
        {
            string[] ps = (arg ?? "").Split(new char[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            if (ps.Length < 6) return "ERR args";
            int instId;
            if (!int.TryParse(ps[0], out instId)) return "ERR bad-id";

            float rRate, rIterLen, rIterPct, rYearLen, rYearPct;
            if (!float.TryParse(ps[1], NumberStyles.Float, CultureInfo.InvariantCulture, out rRate) ||
                !float.TryParse(ps[2], NumberStyles.Float, CultureInfo.InvariantCulture, out rIterLen) ||
                !float.TryParse(ps[3], NumberStyles.Float, CultureInfo.InvariantCulture, out rIterPct) ||
                !float.TryParse(ps[4], NumberStyles.Float, CultureInfo.InvariantCulture, out rYearLen) ||
                !float.TryParse(ps[5], NumberStyles.Float, CultureInfo.InvariantCulture, out rYearPct))
                return "ERR bad-num";

            bool markStudied = ps.Length >= 7 && ps[6] == "1";

            object g = FindGeyserByInstId(instId);
            if (g == null) return "ERR not-found";
            object cfg = s_fGeyserConfig != null ? s_fGeyserConfig.GetValue(g) : null;
            if (cfg == null) return "ERR no-cfg";

            s_fGicRateRoll.SetValue(cfg, ClampRollSafe(rRate));
            s_fGicIterLenRoll.SetValue(cfg, ClampRollSafe(rIterLen));
            s_fGicIterPctRoll.SetValue(cfg, ClampRollSafe(rIterPct));
            s_fGicYearLenRoll.SetValue(cfg, ClampRollSafe(rYearLen));
            s_fGicYearPctRoll.SetValue(cfg, ClampRollSafe(rYearPct));

            s_mGicInit.Invoke(cfg, new object[] { true });
            if (s_mGeyserUpdateMod != null) s_mGeyserUpdateMod.Invoke(g, null);
            ClearGeyserMemoizers(g);

            if (markStudied && s_fGeyserStudyable != null)
                MarkStudyableStudied(s_fGeyserStudyable.GetValue(g));
            if (s_mGeyserRefreshMeter != null)
                try { s_mGeyserRefreshMeter.Invoke(g, null); } catch { }

            float avgKgS = (float)s_mGicGetAvg.Invoke(cfg, null);
            float emitKgS = (float)s_mGicGetEmit.Invoke(cfg, null);
            object gt = s_mGicGetType != null ? s_mGicGetType.Invoke(cfg, null) : null;
            float pct = ComputeAnalyticalPercentile(gt, avgKgS, 0f, 1f);
            byte grade = pct >= 85f ? (byte)1 : (pct >= 65f ? (byte)2 : (pct >= 35f ? (byte)3 : (byte)4));
            return string.Format(CultureInfo.InvariantCulture, "OK set:{0}|{1:0.###}|{2:0.###}|{3}|{4:0.#}",
                instId, avgKgS * 1000f, emitKgS * 1000f, grade, pct);
        }

        static string CmdGeyserType(string arg)
        {
            string[] ps = (arg ?? "").Split(new char[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            if (ps.Length < 7) return "ERR args";
            int instId;
            if (!int.TryParse(ps[0], out instId)) return "ERR bad-id";
            string targetPrefabId = ps[1].Trim();
            float rRate, rIterLen, rIterPct, rYearLen, rYearPct;
            if (!float.TryParse(ps[2], NumberStyles.Float, CultureInfo.InvariantCulture, out rRate) ||
                !float.TryParse(ps[3], NumberStyles.Float, CultureInfo.InvariantCulture, out rIterLen) ||
                !float.TryParse(ps[4], NumberStyles.Float, CultureInfo.InvariantCulture, out rIterPct) ||
                !float.TryParse(ps[5], NumberStyles.Float, CultureInfo.InvariantCulture, out rYearLen) ||
                !float.TryParse(ps[6], NumberStyles.Float, CultureInfo.InvariantCulture, out rYearPct))
                return "ERR bad-num";
            bool keepStudied = ps.Length >= 8 && ps[7] == "1";

            if (s_mAssetsGetPrefab == null || s_cTagStr == null || s_mUtilKInst2 == null || s_mUtilKDest1 == null)
                return "ERR no-util-api";

            object oldG = FindGeyserByInstId(instId);
            if (oldG == null) return "ERR not-found";

            object tag = s_cTagStr.Invoke(new object[] { targetPrefabId });
            object prefab = s_mAssetsGetPrefab.Invoke(null, new object[] { tag });
            if (prefab == null) return "ERR unknown-prefab";

            object prefabGeyser = s_mGoGetComp != null ? s_mGoGetComp.Invoke(prefab, new object[] { s_tGeyser }) : null;
            if (prefabGeyser == null) return "ERR not-a-geyser";

            bool wasStudied = false;
            if (s_fGeyserStudyable != null && s_fStudyStudied != null)
            {
                object oldSt = s_fGeyserStudyable.GetValue(oldG);
                if (oldSt != null)
                {
                    object sv = s_fStudyStudied.GetValue(oldSt);
                    if (sv is bool) wasStudied = (bool)sv;
                }
            }

            PropertyInfo pCompGo = s_asmCore.GetType("UnityEngine.Component", true).GetProperty("gameObject", ALL);
            object oldGo = pCompGo.GetValue(oldG, null);
            object oldTr = s_pCompTransform.GetValue(oldG, null);
            object oldPos = s_mTrGetPos.Invoke(oldTr, null);

            s_mUtilKDest1.Invoke(null, new object[] { oldGo });

            object newGo = s_mUtilKInst2.Invoke(null, new object[] { prefab, oldPos });
            if (newGo == null) return "ERR instantiate-failed";

            object newG = s_mGoGetComp.Invoke(newGo, new object[] { s_tGeyser });
            object newGc = s_tGeyserCfg != null ? s_mGoGetComp.Invoke(newGo, new object[] { s_tGeyserCfg }) : null;
            object typeHash = (newGc != null && s_fGcPresetType != null) ? s_fGcPresetType.GetValue(newGc) : null;

            rRate = ClampRollSafe(rRate);
            rIterLen = ClampRollSafe(rIterLen);
            rIterPct = ClampRollSafe(rIterPct);
            rYearLen = ClampRollSafe(rYearLen);
            rYearPct = ClampRollSafe(rYearPct);

            if (newG != null && typeHash != null && s_tGeyserInstCfg != null)
            {
                object cfg = s_fGeyserConfig.GetValue(newG);
                if (cfg == null)
                {
                    cfg = Activator.CreateInstance(s_tGeyserInstCfg);
                    s_fGeyserConfig.SetValue(newG, cfg);
                }
                s_fGicTypeId.SetValue(cfg, typeHash);
                s_fGicRateRoll.SetValue(cfg, rRate);
                s_fGicIterLenRoll.SetValue(cfg, rIterLen);
                s_fGicIterPctRoll.SetValue(cfg, rIterPct);
                s_fGicYearLenRoll.SetValue(cfg, rYearLen);
                s_fGicYearPctRoll.SetValue(cfg, rYearPct);
                s_mGicInit.Invoke(cfg, new object[] { true });
            }

            if (s_mGoSetActive != null)
                s_mGoSetActive.Invoke(newGo, new object[] { true });

            if (newG != null)
            {
                // Re-apply in case OnSpawn recreated configuration
                object cfg2 = s_fGeyserConfig.GetValue(newG);
                if (cfg2 != null)
                {
                    if (typeHash != null) s_fGicTypeId.SetValue(cfg2, typeHash);
                    s_fGicRateRoll.SetValue(cfg2, rRate);
                    s_fGicIterLenRoll.SetValue(cfg2, rIterLen);
                    s_fGicIterPctRoll.SetValue(cfg2, rIterPct);
                    s_fGicYearLenRoll.SetValue(cfg2, rYearLen);
                    s_fGicYearPctRoll.SetValue(cfg2, rYearPct);
                    s_mGicInit.Invoke(cfg2, new object[] { true });
                }
                if (s_mGeyserUpdateMod != null) s_mGeyserUpdateMod.Invoke(newG, null);
                ClearGeyserMemoizers(newG);
                if (s_mGeyserGenName != null) try { s_mGeyserGenName.Invoke(newG, null); } catch { }
                if ((wasStudied || keepStudied) && s_fGeyserStudyable != null)
                    MarkStudyableStudied(s_fGeyserStudyable.GetValue(newG));
                if (s_mGeyserRefreshMeter != null)
                    try { s_mGeyserRefreshMeter.Invoke(newG, null); } catch { }

                object cfgFinal = s_fGeyserConfig.GetValue(newG);
                float avgKgS = cfgFinal != null ? (float)s_mGicGetAvg.Invoke(cfgFinal, null) : 0f;
                float emitKgS = cfgFinal != null ? (float)s_mGicGetEmit.Invoke(cfgFinal, null) : 0f;
                object gt = (cfgFinal != null && s_mGicGetType != null) ? s_mGicGetType.Invoke(cfgFinal, null) : null;
                float pct = ComputeAnalyticalPercentile(gt, avgKgS, 0f, 1f);
                byte grade = pct >= 85f ? (byte)1 : (pct >= 65f ? (byte)2 : (pct >= 35f ? (byte)3 : (byte)4));
                return string.Format(CultureInfo.InvariantCulture, "OK replaced:{0}|{1:0.###}|{2:0.###}|{3}|{4:0.#}",
                    GetUnityInstanceId(newG), avgKgS * 1000f, emitKgS * 1000f, grade, pct);
            }
            return "OK replaced:0|0|0|0|50";
        }

        static string CmdGeyserFocus(string arg)
        {
            int instId;
            if (!int.TryParse((arg ?? "").Trim(), out instId)) return "ERR bad-id";
            object g = FindGeyserByInstId(instId);
            if (g == null) return "ERR not-found";

            try
            {
                if (s_mGetMyWorldId != null && s_fClusterMgrInst != null && s_mClusterSetActiveWorld != null)
                {
                    int wid = (int)s_mGetMyWorldId.Invoke(null, new object[] { g });
                    object cm = s_fClusterMgrInst.GetValue(null);
                    if (cm != null) s_mClusterSetActiveWorld.Invoke(cm, new object[] { wid });
                }
            }
            catch { }

            object cam = s_fCamCtrlInst != null ? s_fCamCtrlInst.GetValue(null) : null;
            if (cam == null || s_mCamSetTargetPos == null) return "ERR no-camera";
            object tr = s_pCompTransform.GetValue(g, null);
            object pos = s_mTrGetPos.Invoke(tr, null);
            s_mCamSetTargetPos.Invoke(cam, new object[] { pos, 8f, true });
            return "OK focus:" + instId;
        }

        // ==================== 喷泉实时追踪（GeyserTooltip，5 Hz 轮询） ====================

        // 由游戏时钟与配置周期推算当前阶段：1=喷发中 / 2=间隔中（活跃期） / 3=休眠中 / 0=未知
        static void ComputeGeyserPhase(object g, object cfg, out int phase, out float remain)
        {
            phase = 0;
            remain = 0f;
            if (g == null || cfg == null) return;
            try
            {
                // 优先用 double 版生命周期时间，避免大周期存档里 float 精度损失
                double lifeD = 0.0;
                if (s_mGeyserLifeTimeD != null) lifeD = (double)s_mGeyserLifeTimeD.Invoke(g, null);
                else if (s_mGeyserLifeTime != null) lifeD = (double)(float)s_mGeyserLifeTime.Invoke(g, null);
                else return;
                float yearLen = (float)s_mGicGetYearLen.Invoke(cfg, null);
                float yearOn = (float)s_mGicGetYearOnDur.Invoke(cfg, null);
                float iterLen = (float)s_mGicGetIterLen.Invoke(cfg, null);
                float onDur = (float)s_mGicGetOnDur.Invoke(cfg, null);
                if (yearLen <= 0f || iterLen <= 0f) return;
                double t = lifeD % (double)yearLen;
                if (t < 0.0) t += (double)yearLen;
                if (t >= (double)yearOn)
                {
                    phase = 3;
                    remain = (float)((double)yearLen - t);
                    return;
                }
                double ti = t % (double)iterLen;
                if (ti < (double)onDur)
                {
                    phase = 1;
                    remain = (float)((double)onDur - ti);
                }
                else
                {
                    phase = 2;
                    remain = (float)((double)iterLen - ti);
                }
            }
            catch { }
        }

        static int GeyserCellSafe(object g)
        {
            try
            {
                object tr = s_pCompTransform != null ? s_pCompTransform.GetValue(g, null) : null;
                object pos = (tr != null && s_mTrGetPos != null) ? s_mTrGetPos.Invoke(tr, null) : null;
                if (pos != null && s_mGridPosToCell != null)
                    return (int)s_mGridPosToCell.Invoke(null, new object[] { pos });
            }
            catch { }
            return -1;
        }

        // GEYSERTRACK <instId> <radiusCells | SCREEN:frac>：instId>0 跟踪指定喷泉；=0 取屏幕中心比例范围(如 0.30)或 radius 格内最近喷泉
        static string CmdGeyserTrack(string arg)
        {
            string[] ps = (arg ?? "").Split(new char[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            int instId = 0;
            bool screenMode = false;
            float screenFrac = 0.30f;
            float radius = 6f;
            if (ps.Length >= 1) int.TryParse(ps[0], out instId);
            if (ps.Length >= 2)
            {
                if (ps[1].StartsWith("SCREEN:", StringComparison.OrdinalIgnoreCase))
                {
                    screenMode = true;
                    float.TryParse(ps[1].Substring(7), NumberStyles.Float, CultureInfo.InvariantCulture, out screenFrac);
                    if (screenFrac < 0.05f) screenFrac = 0.05f;
                    if (screenFrac > 0.85f) screenFrac = 0.85f;
                }
                else
                {
                    float.TryParse(ps[1], NumberStyles.Float, CultureInfo.InvariantCulture, out radius);
                    if (radius < 1f) radius = 1f;
                    if (radius > 60f) radius = 60f;
                }
            }

            object cam = CamInstance();
            if (cam == null) return "ERR no-camera";
            float camX, camY;
            if (!ReadCamCenter(cam, out camX, out camY)) return "ERR no-camera";
            int camCell;
            bool camOk = ResolveActiveCell(camX, camY, out camCell);
            int camWorld = ReadActiveWorldId();
            int width = 0;
            try { if (s_fGridW != null) width = (int)s_fGridW.GetValue(null); } catch { }

            float orthoSize = ReadCamOrthoSizeLive(cam);
            float aspect = ReadCamAspect(cam);
            float screenH = Math.Max(4f, 2f * orthoSize);
            float screenW = Math.Max(4f, screenH * aspect);

            object target = null;
            int targetWorld = -1;
            int targetCell = -1;
            double bestMetric = double.MaxValue;
            double bestDist = double.MaxValue;
            float dist = -1f;
            int pct = -1;
            bool near = false;

            if (instId > 0)
            {
                target = FindGeyserByInstId(instId);
                if (target == null) return "ERR no-geyser";
                targetCell = GeyserCellSafe(target);
                try
                {
                    if (s_mGetMyWorldId != null)
                        targetWorld = (int)s_mGetMyWorldId.Invoke(null, new object[] { target });
                }
                catch { targetWorld = -1; }
                if (width > 0 && targetCell >= 0)
                {
                    double gx = (targetCell % width) + 0.5;
                    double gy = (targetCell / width) + 1.5;
                    double dx = gx - camX;
                    double dy = gy - camY;
                    dist = (float)Math.Sqrt(dx * dx + dy * dy);
                    double nx = dx / screenW;
                    double ny = dy / screenH;
                    double vr = Math.Sqrt(nx * nx + ny * ny);
                    pct = (int)Math.Round(vr * 100.0);
                    near = screenMode ? (vr <= screenFrac) : (dist <= radius);
                }
            }
            else
            {
                List<object> all = CollectAllLiveGeysers();
                if (all.Count == 0) return "ERR none";
                if (width <= 0) return "ERR no-camera";
                for (int i = 0; i < all.Count; i++)
                {
                    object g = all[i];
                    if (g == null) continue;
                    int wid = -1;
                    try
                    {
                        if (s_mGetMyWorldId != null)
                            wid = (int)s_mGetMyWorldId.Invoke(null, new object[] { g });
                    }
                    catch { wid = -1; }
                    if (camWorld >= 0 && wid >= 0 && wid != camWorld) continue;
                    int gc = GeyserCellSafe(g);
                    if (gc < 0) continue;
                    double gx = (gc % width) + 0.5;
                    double gy = (gc / width) + 1.5;
                    double dx = gx - camX;
                    double dy = gy - camY;
                    double d = Math.Sqrt(dx * dx + dy * dy);
                    double nx = dx / screenW;
                    double ny = dy / screenH;
                    double vr = Math.Sqrt(nx * nx + ny * ny);

                    if (screenMode)
                    {
                        if (vr > screenFrac) continue;
                        if (vr < bestMetric - 1e-6 || (Math.Abs(vr - bestMetric) <= 1e-6 && d < bestDist))
                        {
                            bestMetric = vr;
                            bestDist = d;
                            pct = (int)Math.Round(vr * 100.0);
                            target = g;
                            targetWorld = wid;
                            targetCell = gc;
                        }
                    }
                    else
                    {
                        if (d > radius) continue;
                        if (d < bestDist)
                        {
                            bestDist = d;
                            pct = (int)Math.Round(vr * 100.0);
                            target = g;
                            targetWorld = wid;
                            targetCell = gc;
                        }
                    }
                }
                if (target == null) return "ERR none";
                dist = (float)bestDist;
                near = true;
                instId = GetUnityInstanceId(target);
            }

            object cfg = s_fGeyserConfig != null ? s_fGeyserConfig.GetValue(target) : null;
            int phase = 0;
            float remain = 0f;
            ComputeGeyserPhase(target, cfg, out phase, out remain);
            return string.Format(CultureInfo.InvariantCulture,
                "OK inst:{0}|phase:{1}|remain:{2:0.#}|world:{3}|cell:{4}|camcell:{5}|dist:{6:0.##}|pct:{7}|inrange:{8}",
                instId, phase, remain, targetWorld, targetCell, camOk ? camCell : -1, dist, pct, near ? 1 : 0);
        }

        // ==================== M1-③：移民候选重抽 + 打印舱方案 ====================

        static FieldInfo FindFieldChain(Type t, string name)
        {
            for (Type cur = t; cur != null; cur = cur.BaseType)
            {
                FieldInfo f = cur.GetField(name, ALL | BindingFlags.DeclaredOnly);
                if (f != null) return f;
            }
            return null;
        }

        static bool IsUnityAlive(object obj)
        {
            if (obj == null) return false;
            try { return !obj.Equals(null); }
            catch { return false; }
        }

        static string SanitizeProtoToken(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            return CleanRichText(s)
                .Replace('\r', ' ')
                .Replace('\n', ' ')
                .Replace('|', '/')
                .Replace(';', '，')
                .Replace(':', '：')
                .Replace(',', '，')
                .Trim();
        }

        static int ReadHashedStringHash(object hsObj)
        {
            if (hsObj == null) return 0;
            if (s_fHsHash != null)
            {
                try { return Convert.ToInt32(s_fHsHash.GetValue(hsObj)); }
                catch { }
            }
            try { return hsObj.GetHashCode(); }
            catch { return 0; }
        }

        static string ReadTagNameStr(object tag)
        {
            if (tag == null) return "";
            try
            {
                if (s_pTagName != null) return s_pTagName.GetValue(tag, null) as string ?? "";
                return tag.ToString() ?? "";
            }
            catch { return ""; }
        }

        static bool IsDlc3ActiveForCurrentSave()
        {
            string dlc3 = "DLC3_ID";
            if (s_fDlc3Id != null)
            {
                try
                {
                    string v = s_fDlc3Id.GetValue(null) as string;
                    if (!string.IsNullOrEmpty(v)) dlc3 = v;
                }
                catch { }
            }
            if (s_mGameIsDlcActive != null)
            {
                try { return (bool)s_mGameIsDlcActive.Invoke(null, new object[] { dlc3 }); }
                catch { }
            }
            if (s_mDlcIsContentActive != null)
            {
                try { return (bool)s_mDlcIsContentActive.Invoke(null, new object[] { dlc3 }); }
                catch { }
            }
            return false;
        }

        static object GetImmigrationInstance()
        {
            if (s_tImmigration == null) return null;
            if (s_fImmigrationInst != null && s_fImmigrationInst.IsStatic)
                return s_fImmigrationInst.GetValue(null);
            if (s_pImmigrationInst != null && s_pImmigrationInst.GetGetMethod(true) != null && s_pImmigrationInst.GetGetMethod(true).IsStatic)
                return s_pImmigrationInst.GetValue(null, null);
            return null;
        }

        static IList GetSkillGroupResources()
        {
            if (s_mDbGet == null || s_fDbSkillGroups == null) return null;
            object db = s_mDbGet.Invoke(null, null);
            object sgSet = db != null ? s_fDbSkillGroups.GetValue(db) : null;
            if (sgSet == null) return null;
            FieldInfo fr = FindFieldChain(sgSet.GetType(), "resources");
            return fr != null ? (fr.GetValue(sgSet) as IList) : null;
        }

        static string ReadSkillGroupId(object sg)
        {
            if (sg == null || s_fSgId == null) return "";
            try { return s_fSgId.GetValue(sg) as string ?? ""; }
            catch { return ""; }
        }

        static string ReadSkillGroupName(object sg)
        {
            if (sg == null) return "";
            string raw = null;
            if (s_fSgName != null)
            {
                try { raw = s_fSgName.GetValue(sg) as string; }
                catch { }
            }
            string id = ReadSkillGroupId(sg);
            if (string.IsNullOrEmpty(raw)) return id;
            string clean = SanitizeProtoToken(raw);
            return clean.Length > 0 ? clean : id;
        }

        static object FindSkillGroupById(string sgId)
        {
            if (string.IsNullOrEmpty(sgId)) return null;
            IList res = GetSkillGroupResources();
            if (res == null) return null;
            for (int i = 0; i < res.Count; i++)
            {
                object sg = res[i];
                if (sg != null && string.Equals(ReadSkillGroupId(sg), sgId, StringComparison.OrdinalIgnoreCase))
                    return sg;
            }
            return null;
        }

        static string CmdSkillGroups()
        {
            IList res = GetSkillGroupResources();
            if (res == null) return "ERR no-skillgroups";
            List<string> rows = new List<string>();
            for (int i = 0; i < res.Count; i++)
            {
                object sg = res[i];
                if (sg == null) continue;
                string id = ReadSkillGroupId(sg);
                if (string.IsNullOrEmpty(id)) continue;
                string name = ReadSkillGroupName(sg);
                bool allow = true;
                if (s_fSgAllowApt != null)
                {
                    try { allow = (bool)s_fSgAllowApt.GetValue(sg); }
                    catch { }
                }
                rows.Add(id + "|" + name + "|" + (allow ? "1" : "0"));
            }
            return "OK skillgroups:" + rows.Count + (rows.Count > 0 ? ("\n" + string.Join("\n", rows.ToArray())) : "");
        }

        static string JoinCsvSafe(IEnumerable items, Dictionary<int, string> hashMap, bool asHashed)
        {
            if (items == null) return "";
            List<string> vals = new List<string>();
            foreach (object it in items)
            {
                if (it == null) continue;
                string s = null;
                if (asHashed)
                {
                    int h = ReadHashedStringHash(it);
                    if (hashMap != null) hashMap.TryGetValue(h, out s);
                }
                else
                {
                    s = it as string;
                }
                if (!string.IsNullOrEmpty(s)) vals.Add(s.Replace('|', '/').Replace(',', '，').Trim());
            }
            return string.Join(",", vals.ToArray());
        }

        static string CmdTraitRules()
        {
            if (s_tDupStats == null) return "ERR no-dupstats";
            Dictionary<int, string> sgByHash = new Dictionary<int, string>();
            IList sgs = GetSkillGroupResources();
            if (sgs != null && s_fSgIdHash != null)
            {
                for (int i = 0; i < sgs.Count; i++)
                {
                    object sg = sgs[i];
                    if (sg == null) continue;
                    string sgId = ReadSkillGroupId(sg);
                    if (string.IsNullOrEmpty(sgId)) continue;
                    object hs = s_fSgIdHash.GetValue(sg);
                    sgByHash[ReadHashedStringHash(hs)] = sgId;
                }
            }

            string[] listNames = new string[]
            {
                "GOODTRAITS", "BADTRAITS", "BIONICUPGRADETRAITS",
                "BIONICBUGTRAITS", "STRESSTRAITS", "JOYTRAITS"
            };
            List<string> rows = new List<string>();
            FieldInfo fId = null, fReq = null, fForb = null, fMutTr = null, fMutApt = null;

            for (int c = 0; c < listNames.Length; c++)
            {
                FieldInfo lf = s_tDupStats.GetField(listNames[c], ALL);
                IEnumerable items = lf != null ? (lf.GetValue(null) as IEnumerable) : null;
                if (items == null) continue;
                foreach (object tv in items)
                {
                    if (tv == null) continue;
                    if (fId == null)
                    {
                        Type tvt = tv.GetType();
                        fId = tvt.GetField("id", ALL);
                        fReq = tvt.GetField("requiredDlcIds", ALL);
                        fForb = tvt.GetField("forbiddenDlcIds", ALL);
                        fMutTr = tvt.GetField("mutuallyExclusiveTraits", ALL);
                        fMutApt = tvt.GetField("mutuallyExclusiveAptitudes", ALL);
                    }
                    string tid = fId != null ? (fId.GetValue(tv) as string) : null;
                    if (string.IsNullOrEmpty(tid)) continue;
                    string req = fReq != null ? JoinCsvSafe(fReq.GetValue(tv) as IEnumerable, null, false) : "";
                    string forb = fForb != null ? JoinCsvSafe(fForb.GetValue(tv) as IEnumerable, null, false) : "";
                    string mutTr = fMutTr != null ? JoinCsvSafe(fMutTr.GetValue(tv) as IEnumerable, null, false) : "";
                    string mutApt = fMutApt != null ? JoinCsvSafe(fMutApt.GetValue(tv) as IEnumerable, sgByHash, true) : "";
                    rows.Add(tid + "|" + listNames[c] + "|" + req + "|" + forb + "|" + mutTr + "|" + mutApt);
                }
            }
            return "OK rules:" + rows.Count + (rows.Count > 0 ? ("\n" + string.Join("\n", rows.ToArray())) : "");
        }

        static HashSet<string> CollectTraitPoolIds(params string[] listNames)
        {
            HashSet<string> set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (s_tDupStats == null || listNames == null) return set;
            FieldInfo fId = null;
            for (int c = 0; c < listNames.Length; c++)
            {
                FieldInfo lf = s_tDupStats.GetField(listNames[c], ALL);
                IEnumerable items = lf != null ? (lf.GetValue(null) as IEnumerable) : null;
                if (items == null) continue;
                foreach (object tv in items)
                {
                    if (tv == null) continue;
                    if (fId == null) fId = tv.GetType().GetField("id", ALL) ?? tv.GetType().GetField("Id", ALL);
                    string tid = fId != null ? (fId.GetValue(tv) as string) : (tv as string);
                    if (!string.IsNullOrEmpty(tid)) set.Add(tid);
                }
            }
            return set;
        }

        static HashSet<string> GetProtectedBionicTraits()
        {
            HashSet<string> set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (s_fBionicDefTraits != null)
            {
                try
                {
                    IEnumerable items = s_fBionicDefTraits.GetValue(null) as IEnumerable;
                    if (items != null)
                        foreach (object it in items)
                            if (it is string && !string.IsNullOrEmpty((string)it)) set.Add((string)it);
                }
                catch { }
            }
            return set;
        }

        static bool IsImmigrantScreenOpen(out object screen, out IList containers, out bool isStarter, out int screenHash)
        {
            screen = null;
            containers = null;
            isStarter = false;
            screenHash = 0;

            object cand = null;
            IList candContainers = null;
            if (s_tImmigrantScreen != null && s_fImmigrantScreenInst != null)
            {
                object immScr = s_fImmigrantScreenInst.GetValue(null);
                if (IsUnityAlive(immScr) && IsGameObjectActiveInHierarchy(immScr))
                {
                    IList cs = s_fCscContainers != null ? (s_fCscContainers.GetValue(immScr) as IList) : null;
                    if (cs != null && cs.Count > 0)
                    {
                        cand = immScr;
                        candContainers = cs;
                    }
                }
            }

            if (cand == null && s_tMinionSelectScreen != null && s_mUnityFindObjects != null)
            {
                try
                {
                    Array found = s_mUnityFindObjects.Invoke(null, new object[] { s_tMinionSelectScreen }) as Array;
                    if (found != null)
                    {
                        for (int i = 0; i < found.Length; i++)
                        {
                            object scr = found.GetValue(i);
                            if (!IsUnityAlive(scr) || !IsGameObjectActiveInHierarchy(scr)) continue;
                            IList cs = s_fCscContainers != null ? (s_fCscContainers.GetValue(scr) as IList) : null;
                            if (cs != null && cs.Count > 0)
                            {
                                cand = scr;
                                candContainers = cs;
                                break;
                            }
                        }
                    }
                }
                catch { }
            }

            if (cand == null || candContainers == null || candContainers.Count == 0)
            {
                if (s_wasImmigrantScreenOpen)
                {
                    s_wasImmigrantScreenOpen = false;
                    s_stagedImmigrants.Clear();
                    s_stagedScreenHash = 0;
                }
                return false;
            }

            screen = cand;
            containers = candContainers;

            if (s_pCscIsStarter != null)
            {
                try { isStarter = (bool)s_pCscIsStarter.GetValue(screen, null); }
                catch { }
            }

            if (!s_wasImmigrantScreenOpen)
                s_wasImmigrantScreenOpen = true;

            unchecked
            {
                int h = 17;
                h = h * 31 + GetUnityInstanceId(screen);
                h = h * 31 + containers.Count;
                for (int i = 0; i < containers.Count; i++)
                {
                    object c = containers[i];
                    h = h * 31 + (IsUnityAlive(c) ? GetUnityInstanceId(c) : 0);
                }
                if (h == 0) h = 1;
                screenHash = h;
            }
            if (s_stagedScreenHash != screenHash)
            {
                s_stagedImmigrants.Clear();
                s_stagedScreenHash = screenHash;
            }
            return true;
        }

        static string ReadStatsModel(object stats)
        {
            if (stats == null || s_fMssPersonality == null) return "Minion";
            object pers = s_fMssPersonality.GetValue(stats);
            if (pers == null || s_fPersonalityModel == null) return "Minion";
            string m = ReadTagNameStr(s_fPersonalityModel.GetValue(pers));
            return string.IsNullOrEmpty(m) ? "Minion" : SanitizeProtoToken(m);
        }

        static string ReadStatsName(object stats)
        {
            if (stats == null) return "";
            string n = s_fMssName != null ? (s_fMssName.GetValue(stats) as string) : null;
            return SanitizeProtoToken(n ?? "");
        }

        static string FormatCharacterSlotLine(int slotIdx, object stats, bool staged, string origName)
        {
            string name = ReadStatsName(stats);
            string model = ReadStatsModel(stats);

            StringBuilder attrSb = new StringBuilder();
            IDictionary levels = s_fMssStartingLevels != null ? (s_fMssStartingLevels.GetValue(stats) as IDictionary) : null;
            for (int a = 0; a < s_dupeAttrIds.Length; a++)
            {
                string aid = s_dupeAttrIds[a];
                int val = 0;
                if (levels != null && levels.Contains(aid))
                {
                    try { val = Convert.ToInt32(levels[aid]); }
                    catch { }
                }
                if (attrSb.Length > 0) attrSb.Append(',');
                attrSb.Append(aid).Append(':').Append(val.ToString(CultureInfo.InvariantCulture));
            }

            StringBuilder aptSb = new StringBuilder();
            IDictionary apts = s_fMssSkillAptitudes != null ? (s_fMssSkillAptitudes.GetValue(stats) as IDictionary) : null;
            if (apts != null)
            {
                foreach (DictionaryEntry de in apts)
                {
                    if (de.Key == null || de.Value == null) continue;
                    float fv = 0f;
                    try { fv = Convert.ToSingle(de.Value); }
                    catch { }
                    if (fv <= 0f) continue;
                    string sgId = ReadSkillGroupId(de.Key);
                    string sgName = ReadSkillGroupName(de.Key);
                    if (string.IsNullOrEmpty(sgId)) continue;
                    if (aptSb.Length > 0) aptSb.Append(',');
                    aptSb.Append(sgId).Append(':').Append(SanitizeProtoToken(sgName));
                }
            }

            StringBuilder trSb = new StringBuilder();
            IList tlist = s_fMssTraits != null ? (s_fMssTraits.GetValue(stats) as IList) : null;
            if (tlist != null)
            {
                for (int t = 0; t < tlist.Count; t++)
                {
                    object tr = tlist[t];
                    if (tr == null) continue;
                    string tid = ReadTraitId(tr);
                    if (string.IsNullOrEmpty(tid)) continue;
                    string tname = s_mTraitGetName != null ? (s_mTraitGetName.Invoke(tr, null) as string ?? tid) : tid;
                    bool pos = s_fTraitPositive != null && (bool)s_fTraitPositive.GetValue(tr);
                    if (trSb.Length > 0) trSb.Append(';');
                    trSb.Append(tid).Append(':').Append(SanitizeProtoToken(tname)).Append(':').Append(pos ? "1" : "0");
                }
            }

            string stressStr = "";
            object sTr = s_fMssStressTrait != null ? s_fMssStressTrait.GetValue(stats) : null;
            if (sTr != null)
            {
                string sid = ReadTraitId(sTr);
                string snm = s_mTraitGetName != null ? (s_mTraitGetName.Invoke(sTr, null) as string ?? sid) : sid;
                if (!string.IsNullOrEmpty(sid)) stressStr = sid + ":" + SanitizeProtoToken(snm);
            }

            string joyStr = "";
            object jTr = s_fMssJoyTrait != null ? s_fMssJoyTrait.GetValue(stats) : null;
            if (jTr != null)
            {
                string jid = ReadTraitId(jTr);
                string jnm = s_mTraitGetName != null ? (s_mTraitGetName.Invoke(jTr, null) as string ?? jid) : jid;
                if (!string.IsNullOrEmpty(jid)) joyStr = jid + ":" + SanitizeProtoToken(jnm);
            }

            return "CHAR|" + slotIdx.ToString(CultureInfo.InvariantCulture) + "|"
                + (staged ? "1" : "0") + "|"
                + name + "|"
                + model + "|"
                + attrSb.ToString() + "|"
                + aptSb.ToString() + "|"
                + trSb.ToString() + "|"
                + stressStr + "|"
                + joyStr + "|"
                + SanitizeProtoToken(origName);
        }

        static string ResolveCarePackageName(string itemId)
        {
            if (string.IsNullOrEmpty(itemId)) return "";
            try
            {
                if (s_cTagStr != null && s_mAssetsGetPrefab != null)
                {
                    object tag = s_cTagStr.Invoke(new object[] { itemId });
                    object prefab = tag != null ? s_mAssetsGetPrefab.Invoke(null, new object[] { tag }) : null;
                    if (IsUnityAlive(prefab))
                    {
                        string nm = ReadEntityFriendlyName(prefab, "");
                        if (!string.IsNullOrEmpty(nm) && !string.Equals(nm, itemId, StringComparison.OrdinalIgnoreCase))
                            return SanitizeProtoToken(nm);
                    }
                }
            }
            catch { }
            string u = itemId.ToUpperInvariant();
            string[] prefixes = new string[]
            {
                "STRINGS.ITEMS.", "STRINGS.ELEMENTS.", "STRINGS.CREATURES.SPECIES.",
                "STRINGS.CREATURES.SPECIES.SEEDS.", "STRINGS.MISC.TAGS."
            };
            for (int i = 0; i < prefixes.Length; i++)
            {
                string s = TryGetString(prefixes[i] + u + ".NAME");
                if (!string.IsNullOrEmpty(s)) return SanitizeProtoToken(s);
            }
            return SanitizeProtoToken(itemId);
        }

        static string CmdImmigrantState()
        {
            bool avail = false;
            float remain = 0f;
            object imm = GetImmigrationInstance();
            if (imm != null)
            {
                try
                {
                    if (s_mImmigAvail != null) avail = (bool)s_mImmigAvail.Invoke(imm, null);
                    else if (s_pImmigAvail != null) avail = (bool)s_pImmigAvail.GetValue(imm, null);
                    else if (s_fImmigAvail != null) avail = (bool)s_fImmigAvail.GetValue(imm);
                }
                catch { }
                try
                {
                    if (s_fTimeBeforeSpawn != null) remain = Convert.ToSingle(s_fTimeBeforeSpawn.GetValue(imm));
                    else if (s_pTimeBeforeSpawn != null) remain = Convert.ToSingle(s_pTimeBeforeSpawn.GetValue(imm, null));
                }
                catch { }
            }

            bool dlc3 = IsDlc3ActiveForCurrentSave();
            bool canWrite = (s_mCharSetMinion != null && s_cMinionStats5 != null);

            object screen;
            IList containers;
            bool isStarter;
            int screenHash;
            bool open = IsImmigrantScreenOpen(out screen, out containers, out isStarter, out screenHash);
            int count = (open && containers != null) ? containers.Count : 0;

            bool batchApplied = (open && screenHash != 0 && s_autoAppliedBatches.Contains(screenHash));
            StringBuilder sb = new StringBuilder();
            sb.AppendFormat(CultureInfo.InvariantCulture,
                "OK available:{0} time:{1:0.#} open:{2} dlc3:{3} screenHash:{4} canWrite:{5} count:{6} batchApplied:{7}",
                avail ? 1 : 0, remain, open ? 1 : 0, dlc3 ? 1 : 0, screenHash, canWrite ? 1 : 0, count, batchApplied ? 1 : 0);

            if (open && containers != null)
            {
                for (int i = 0; i < containers.Count; i++)
                {
                    object c = containers[i];
                    if (!IsUnityAlive(c)) continue;
                    if (s_tCharContainer != null && s_tCharContainer.IsInstanceOfType(c))
                    {
                        object liveStats = s_fCharStats != null ? s_fCharStats.GetValue(c) : null;
                        string origName = ReadStatsName(liveStats);
                        object stagedObj;
                        bool isStaged = s_stagedImmigrants.TryGetValue(i, out stagedObj) && stagedObj != null;
                        object dispStats = isStaged ? stagedObj : liveStats;
                        if (dispStats != null)
                            sb.Append('\n').Append(FormatCharacterSlotLine(i, dispStats, isStaged, origName));
                    }
                    else if (s_tCareContainer != null && s_tCareContainer.IsInstanceOfType(c))
                    {
                        object info = s_fCareInfo != null ? s_fCareInfo.GetValue(c) : null;
                        string pid = info != null && s_fCareInfoId != null ? (s_fCareInfoId.GetValue(info) as string ?? "") : "";
                        float qty = info != null && s_fCareInfoQty != null ? Convert.ToSingle(s_fCareInfoQty.GetValue(info)) : 0f;
                        string pname = ResolveCarePackageName(pid);
                        sb.Append('\n').Append("PKG|").Append(i.ToString(CultureInfo.InvariantCulture))
                          .Append("|0|").Append(SanitizeProtoToken(pid)).Append('|').Append(pname)
                          .Append('|').Append(qty.ToString("0.##", CultureInfo.InvariantCulture));
                    }
                }
            }
            return sb.ToString();
        }

        static object ResolveTargetModelTag(string modelArg, object fallbackStats, out string err)
        {
            err = null;
            bool wantBio;
            if (string.Equals(modelArg, "bionic", StringComparison.OrdinalIgnoreCase))
            {
                if (!IsDlc3ActiveForCurrentSave()) { err = "ERR dlc3-inactive"; return null; }
                wantBio = true;
            }
            else if (string.Equals(modelArg, "standard", StringComparison.OrdinalIgnoreCase))
            {
                wantBio = false;
            }
            else
            {
                string cur = ReadStatsModel(fallbackStats);
                wantBio = cur.IndexOf("Bionic", StringComparison.OrdinalIgnoreCase) >= 0;
                if (wantBio && !IsDlc3ActiveForCurrentSave()) wantBio = false;
            }

            if (wantBio && s_fBionicCfgModel != null)
                return s_fBionicCfgModel.GetValue(null);
            if (!wantBio && s_fMinionCfgModel != null)
                return s_fMinionCfgModel.GetValue(null);
            if (s_cTagStr != null)
                return s_cTagStr.Invoke(new object[] { wantBio ? "BionicMinion" : "Minion" });
            err = "ERR no-model-tag";
            return null;
        }

        static object ConstructStartingStats(object modelTag, bool isStarter, string guaranteedAptId)
        {
            if (s_cMinionStats5 == null || modelTag == null) return null;
            string apt = string.IsNullOrEmpty(guaranteedAptId) ? null : guaranteedAptId;
            object best = null;
            for (int attempt = 0; attempt < 6; attempt++)
            {
                object st = s_cMinionStats5.Invoke(new object[] { modelTag, isStarter, apt, null, false });
                best = st;
                bool valid = true;
                if (s_fMssIsValid != null && st != null)
                {
                    try { valid = (bool)s_fMssIsValid.GetValue(st); }
                    catch { valid = true; }
                }
                if (valid) break;
            }
            return best;
        }

        static string CmdImmigrantRerollPreview(string arg)
        {
            string[] ps = (arg ?? "").Split(new char[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            if (ps.Length < 1) return "ERR args";
            int slot;
            if (!int.TryParse(ps[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out slot)) return "ERR bad-slot";
            string modelArg = ps.Length > 1 ? ps[1] : "auto";
            string aptArg = ps.Length > 2 && ps[2] != "-" ? ps[2] : null;

            object screen;
            IList containers;
            bool isStarter;
            int screenHash;
            if (!IsImmigrantScreenOpen(out screen, out containers, out isStarter, out screenHash))
                return "ERR screen-closed";
            if (s_cMinionStats5 == null || s_mCharSetMinion == null)
                return "ERR readonly-unsupported";
            if (slot < 0 || slot >= containers.Count)
                return "ERR bad-slot";

            object c = containers[slot];
            if (!IsUnityAlive(c) || s_tCharContainer == null || !s_tCharContainer.IsInstanceOfType(c))
                return "ERR not-char-slot";

            object liveStats = s_fCharStats != null ? s_fCharStats.GetValue(c) : null;
            object stagedPrev;
            object fallback = s_stagedImmigrants.TryGetValue(slot, out stagedPrev) ? stagedPrev : liveStats;

            string mErr;
            object modelTag = ResolveTargetModelTag(modelArg, fallback, out mErr);
            if (modelTag == null) return mErr ?? "ERR no-model-tag";

            object newStats = ConstructStartingStats(modelTag, isStarter, aptArg);
            if (newStats == null) return "ERR generate-failed";

            s_stagedImmigrants[slot] = newStats;
            string origName = ReadStatsName(liveStats);
            return "OK previewed:" + slot.ToString(CultureInfo.InvariantCulture) + "\n"
                + FormatCharacterSlotLine(slot, newStats, true, origName);
        }

        static string CmdImmigrantCommit(string arg)
        {
            object screen;
            IList containers;
            bool isStarter;
            int screenHash;
            if (!IsImmigrantScreenOpen(out screen, out containers, out isStarter, out screenHash))
                return "ERR screen-closed";
            if (s_mCharSetMinion == null)
                return "ERR readonly-unsupported";

            string key = (arg ?? "").Trim();
            List<int> slots = new List<int>();
            if (string.Equals(key, "ALL", StringComparison.OrdinalIgnoreCase))
            {
                foreach (int k in s_stagedImmigrants.Keys) slots.Add(k);
                slots.Sort();
            }
            else
            {
                int slot;
                if (!int.TryParse(key, NumberStyles.Integer, CultureInfo.InvariantCulture, out slot))
                    return "ERR args";
                slots.Add(slot);
            }

            int committed = 0;
            for (int i = 0; i < slots.Count; i++)
            {
                int slot = slots[i];
                object stagedObj;
                if (!s_stagedImmigrants.TryGetValue(slot, out stagedObj) || stagedObj == null) continue;
                if (slot < 0 || slot >= containers.Count) continue;
                object c = containers[slot];
                if (!IsUnityAlive(c) || s_tCharContainer == null || !s_tCharContainer.IsInstanceOfType(c)) continue;
                s_mCharSetMinion.Invoke(c, new object[] { stagedObj });
                s_stagedImmigrants.Remove(slot);
                committed++;
            }
            if (committed == 0 && !string.Equals(key, "ALL", StringComparison.OrdinalIgnoreCase))
                return "ERR not-staged";
            return "OK committed:" + committed.ToString(CultureInfo.InvariantCulture);
        }

        static string CmdImmigrantDiscard(string arg)
        {
            string key = (arg ?? "").Trim();
            if (string.Equals(key, "ALL", StringComparison.OrdinalIgnoreCase))
            {
                int n = s_stagedImmigrants.Count;
                s_stagedImmigrants.Clear();
                return "OK discarded:" + n.ToString(CultureInfo.InvariantCulture);
            }
            int slot;
            if (!int.TryParse(key, NumberStyles.Integer, CultureInfo.InvariantCulture, out slot))
                return "ERR args";
            bool removed = s_stagedImmigrants.Remove(slot);
            return "OK discarded:" + (removed ? "1" : "0");
        }

        static string CmdImmigrantClearStaged()
        {
            s_stagedImmigrants.Clear();
            s_stagedScreenHash = 0;
            s_wasImmigrantScreenOpen = false;
            return "OK cleared";
        }

        static string CmdImmigrantReshufflePkg(string arg)
        {
            int slot;
            if (!int.TryParse((arg ?? "").Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out slot))
                return "ERR args";
            object screen;
            IList containers;
            bool isStarter;
            int screenHash;
            if (!IsImmigrantScreenOpen(out screen, out containers, out isStarter, out screenHash))
                return "ERR screen-closed";
            if (s_mCareReshuffle == null) return "ERR no-reshuffle";
            if (slot < 0 || slot >= containers.Count) return "ERR bad-slot";
            object c = containers[slot];
            if (!IsUnityAlive(c) || s_tCareContainer == null || !s_tCareContainer.IsInstanceOfType(c))
                return "ERR not-pkg-slot";
            s_mCareReshuffle.Invoke(c, new object[] { isStarter });
            return "OK reshuffled:" + slot.ToString(CultureInfo.InvariantCulture);
        }

        sealed class ParsedProfilePayload
        {
            public string Model = "standard";
            public Dictionary<string, int> Attrs = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            public List<string> Apts = new List<string>();
            public List<string> Traits = new List<string>();
            public string Stress = "";
            public string Joy = "";
        }

        static ParsedProfilePayload ParseProfileBase64(string b64)
        {
            byte[] raw = Convert.FromBase64String((b64 ?? "").Trim());
            string txt = Encoding.UTF8.GetString(raw);
            ParsedProfilePayload p = new ParsedProfilePayload();
            string[] lines = txt.Split(new char[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            for (int i = 0; i < lines.Length; i++)
            {
                int eq = lines[i].IndexOf('=');
                if (eq <= 0) continue;
                string k = lines[i].Substring(0, eq).Trim();
                string v = lines[i].Substring(eq + 1).Trim();
                if (k == "m" || k == "model")
                {
                    if (!string.IsNullOrEmpty(v)) p.Model = v;
                }
                else if (k == "a" || k == "attrs")
                {
                    string[] pairs = v.Split(new char[] { ',' }, StringSplitOptions.RemoveEmptyEntries);
                    for (int j = 0; j < pairs.Length; j++)
                    {
                        int c = pairs[j].IndexOf(':');
                        if (c <= 0) continue;
                        int lvl;
                        if (int.TryParse(pairs[j].Substring(c + 1), NumberStyles.Integer, CultureInfo.InvariantCulture, out lvl))
                            p.Attrs[pairs[j].Substring(0, c).Trim()] = Math.Max(0, Math.Min(99, lvl));
                    }
                }
                else if (k == "p" || k == "apts")
                {
                    string[] arr = v.Split(new char[] { ',' }, StringSplitOptions.RemoveEmptyEntries);
                    for (int j = 0; j < arr.Length; j++)
                    {
                        string id = arr[j].Trim();
                        if (id.Length > 0 && !p.Apts.Contains(id)) p.Apts.Add(id);
                    }
                }
                else if (k == "t" || k == "traits")
                {
                    string[] arr = v.Split(new char[] { ',' }, StringSplitOptions.RemoveEmptyEntries);
                    for (int j = 0; j < arr.Length; j++)
                    {
                        string id = arr[j].Trim();
                        if (id.Length > 0 && !p.Traits.Contains(id)) p.Traits.Add(id);
                    }
                }
                else if (k == "s" || k == "stress")
                {
                    p.Stress = v;
                }
                else if (k == "j" || k == "joy")
                {
                    p.Joy = v;
                }
            }
            return p;
        }

        static void SplitSpecialReactionTraits(List<string> traits, ref string stress, ref string joy)
        {
            if (traits == null || traits.Count == 0) return;
            HashSet<string> stressSet = GetStressTraitIdSet();
            HashSet<string> joySet = GetJoyTraitIdSet();
            for (int i = traits.Count - 1; i >= 0; i--)
            {
                string tid = traits[i];
                if (string.IsNullOrEmpty(tid)) continue;
                if (stressSet.Contains(tid))
                {
                    if (string.IsNullOrEmpty(stress)) stress = tid;
                    traits.RemoveAt(i);
                }
                else if (joySet.Contains(tid))
                {
                    if (string.IsNullOrEmpty(joy)) joy = tid;
                    traits.RemoveAt(i);
                }
            }
        }

        static string CmdImmigrantApplyProfile(string arg)
        {
            string[] ps = (arg ?? "").Split(new char[] { ' ' }, 3, StringSplitOptions.RemoveEmptyEntries);
            if (ps.Length < 3) return "ERR args";
            int slot, commitFlag;
            if (!int.TryParse(ps[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out slot)) return "ERR bad-slot";
            if (!int.TryParse(ps[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out commitFlag)) commitFlag = 1;

            object screen;
            IList containers;
            bool isStarter;
            int screenHash;
            if (!IsImmigrantScreenOpen(out screen, out containers, out isStarter, out screenHash))
                return "ERR screen-closed";
            if (s_cMinionStats5 == null || s_mCharSetMinion == null)
                return "ERR readonly-unsupported";

            bool isAutoApply = (commitFlag == 2);
            if (isAutoApply && screenHash != 0 && s_autoAppliedBatches.Contains(screenHash))
                return "OK skipped-already-applied";

            if (slot == -1)
            {
                for (int i = 0; i < containers.Count; i++)
                {
                    if (IsUnityAlive(containers[i]) && s_tCharContainer != null && s_tCharContainer.IsInstanceOfType(containers[i]))
                    {
                        slot = i;
                        break;
                    }
                }
            }
            if (slot < 0 || slot >= containers.Count) return "ERR no-char-slot";
            object container = containers[slot];
            if (!IsUnityAlive(container) || s_tCharContainer == null || !s_tCharContainer.IsInstanceOfType(container))
                return "ERR not-char-slot";

            if (isAutoApply)
            {
                object liveStats = s_fCharStats != null ? s_fCharStats.GetValue(container) : null;
                if (liveStats == null)
                    return "ERR container-initializing";
            }

            ParsedProfilePayload p = ParseProfileBase64(ps[2]);
            SplitSpecialReactionTraits(p.Traits, ref p.Stress, ref p.Joy);
            string mErr;
            object modelTag = ResolveTargetModelTag(p.Model, null, out mErr);
            if (modelTag == null) return mErr ?? "ERR no-model-tag";

            string firstApt = p.Apts.Count > 0 ? p.Apts[0] : null;
            object newStats = ConstructStartingStats(modelTag, isStarter, firstApt);
            if (newStats == null) return "ERR generate-failed";

            IDictionary levels = s_fMssStartingLevels != null ? (s_fMssStartingLevels.GetValue(newStats) as IDictionary) : null;
            if (levels != null && p.Attrs.Count > 0)
            {
                foreach (KeyValuePair<string, int> kv in p.Attrs)
                    levels[kv.Key] = kv.Value;
            }

            if (p.Apts.Count > 0 && s_fMssSkillAptitudes != null)
            {
                IDictionary apts = s_fMssSkillAptitudes.GetValue(newStats) as IDictionary;
                if (apts != null)
                {
                    apts.Clear();
                    for (int i = 0; i < p.Apts.Count; i++)
                    {
                        object sg = FindSkillGroupById(p.Apts[i]);
                        if (sg == null) continue;
                        apts[sg] = 1f;
                        if (levels != null && s_fSgRelevantAttrs != null)
                        {
                            try
                            {
                                IEnumerable relAttrs = s_fSgRelevantAttrs.GetValue(sg) as IEnumerable;
                                if (relAttrs != null)
                                {
                                    foreach (object ra in relAttrs)
                                    {
                                        if (ra == null) continue;
                                        string raid = ReadTraitId(ra);
                                        if (!string.IsNullOrEmpty(raid) && !levels.Contains(raid))
                                            levels[raid] = 0;
                                    }
                                }
                            }
                            catch { }
                        }
                    }
                }
            }

            object dbTraits = GetDbTraitsSet();
            if (p.Traits.Count > 0 && s_fMssTraits != null && dbTraits != null)
            {
                IList tlist = s_fMssTraits.GetValue(newStats) as IList;
                if (tlist != null)
                {
                    HashSet<string> pool = CollectTraitPoolIds("GOODTRAITS", "BADTRAITS", "BIONICUPGRADETRAITS", "BIONICBUGTRAITS", "NEEDTRAITS", "SPECIALTRAITS", "CONGENITALTRAITS");
                    HashSet<string> protectedBionic = GetProtectedBionicTraits();
                    HashSet<string> kept = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    for (int i = tlist.Count - 1; i >= 0; i--)
                    {
                        string tid = ReadTraitId(tlist[i]);
                        bool isBase = string.IsNullOrEmpty(tid)
                            || tid.IndexOf("BaseTrait", StringComparison.OrdinalIgnoreCase) >= 0
                            || protectedBionic.Contains(tid)
                            || !pool.Contains(tid);
                        if (isBase) kept.Add(tid ?? "");
                        else tlist.RemoveAt(i);
                    }
                    for (int i = 0; i < p.Traits.Count; i++)
                    {
                        string tid = p.Traits[i];
                        if (!kept.Add(tid)) continue;
                        object trObj = ResolveTraitById(dbTraits, tid);
                        if (trObj != null) tlist.Add(trObj);
                    }
                }
            }

            if (!string.IsNullOrEmpty(p.Stress) && s_fMssStressTrait != null && dbTraits != null)
            {
                object trObj = ResolveTraitById(dbTraits, p.Stress);
                if (trObj != null) s_fMssStressTrait.SetValue(newStats, trObj);
            }
            if (!string.IsNullOrEmpty(p.Joy) && s_fMssJoyTrait != null && dbTraits != null)
            {
                object trObj = ResolveTraitById(dbTraits, p.Joy);
                if (trObj != null) s_fMssJoyTrait.SetValue(newStats, trObj);
            }

            if (commitFlag != 0)
            {
                s_mCharSetMinion.Invoke(container, new object[] { newStats });
                s_stagedImmigrants.Remove(slot);
                if (isAutoApply && screenHash != 0)
                    s_autoAppliedBatches.Add(screenHash);
            }
            else
            {
                s_stagedImmigrants[slot] = newStats;
            }

            return "OK applied:" + slot.ToString(CultureInfo.InvariantCulture) + "|"
                + ReadStatsName(newStats) + "|" + ReadStatsModel(newStats);
        }

        static string CmdDupProfileApplyLive(string arg)
        {
            string[] ps = (arg ?? "").Split(new char[] { ' ' }, 2, StringSplitOptions.RemoveEmptyEntries);
            if (ps.Length < 2) return "ERR args";
            int instId;
            if (!int.TryParse(ps[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out instId)) return "ERR bad-id";

            object mi = FindMinionByInstId(instId);
            if (mi == null) return "ERR no-dupe";

            string curModel;
            string dupeName = GetDupeNameAndModel(mi, out curModel);
            ParsedProfilePayload p = ParseProfileBase64(ps[1]);
            SplitSpecialReactionTraits(p.Traits, ref p.Stress, ref p.Joy);
            bool curBio = !string.IsNullOrEmpty(curModel) && curModel.IndexOf("Bionic", StringComparison.OrdinalIgnoreCase) >= 0;
            bool targetBio = string.Equals(p.Model, "bionic", StringComparison.OrdinalIgnoreCase);
            if (curBio != targetBio) return "ERR model-mismatch";

            if (p.Attrs.Count > 0 && s_tAttrLevels != null && s_mAttrLevelSet != null)
            {
                object attrLvls = s_mGetComponent.Invoke(mi, new object[] { s_tAttrLevels });
                if (attrLvls != null)
                {
                    foreach (KeyValuePair<string, int> kv in p.Attrs)
                        s_mAttrLevelSet.Invoke(attrLvls, new object[] { kv.Key, kv.Value });
                }
            }

            if (p.Apts.Count > 0)
            {
                int aptWritten;
                SetAptitudesOnLiveDupe(mi, p.Apts, out aptWritten);
            }

            object dbTraits = GetDbTraitsSet();
            object traitsComp = s_tTraits != null ? s_mGetComponent.Invoke(mi, new object[] { s_tTraits }) : null;
            if (traitsComp != null && s_fTraitList != null && dbTraits != null)
            {
                IList tlist = s_fTraitList.GetValue(traitsComp) as IList;
                if (tlist != null && s_mTraitsRemove != null && s_mTraitsAdd != null)
                {
                    if (p.Traits.Count > 0)
                    {
                        HashSet<string> pool = CollectTraitPoolIds("GOODTRAITS", "BADTRAITS", "BIONICUPGRADETRAITS", "BIONICBUGTRAITS", "NEEDTRAITS", "SPECIALTRAITS", "CONGENITALTRAITS");
                        HashSet<string> protectedBionic = GetProtectedBionicTraits();
                        for (int i = tlist.Count - 1; i >= 0; i--)
                        {
                            object tr = tlist[i];
                            string tid = ReadTraitId(tr);
                            if (string.IsNullOrEmpty(tid)) continue;
                            if (tid.IndexOf("BaseTrait", StringComparison.OrdinalIgnoreCase) >= 0 || protectedBionic.Contains(tid))
                                continue;
                            if (pool.Contains(tid))
                                RemoveTraitFromLiveDupe(mi, traitsComp, tr);
                        }
                        for (int i = 0; i < p.Traits.Count; i++)
                        {
                            object trObj = ResolveTraitById(dbTraits, p.Traits[i]);
                            if (trObj == null) continue;
                            bool has = s_mTraitsHasStr != null && (bool)s_mTraitsHasStr.Invoke(traitsComp, new object[] { ReadTraitId(trObj) });
                            if (!has) AddTraitToLiveDupe(mi, traitsComp, trObj);
                        }
                    }

                    if (!string.IsNullOrEmpty(p.Stress))
                    {
                        HashSet<string> sPool = GetStressTraitIdSet();
                        for (int i = tlist.Count - 1; i >= 0; i--)
                        {
                            object tr = tlist[i];
                            string tid = ReadTraitId(tr);
                            if (sPool.Contains(tid)) RemoveTraitFromLiveDupe(mi, traitsComp, tr);
                        }
                        object trObj = ResolveTraitById(dbTraits, p.Stress);
                        if (trObj != null)
                        {
                            bool has = s_mTraitsHasStr != null && (bool)s_mTraitsHasStr.Invoke(traitsComp, new object[] { ReadTraitId(trObj) });
                            if (!has) AddTraitToLiveDupe(mi, traitsComp, trObj);
                        }
                    }

                    if (!string.IsNullOrEmpty(p.Joy))
                    {
                        HashSet<string> jPool = GetJoyTraitIdSet();
                        for (int i = tlist.Count - 1; i >= 0; i--)
                        {
                            object tr = tlist[i];
                            string tid = ReadTraitId(tr);
                            if (jPool.Contains(tid)) RemoveTraitFromLiveDupe(mi, traitsComp, tr);
                        }
                        object trObj = ResolveTraitById(dbTraits, p.Joy);
                        if (trObj != null)
                        {
                            bool has = s_mTraitsHasStr != null && (bool)s_mTraitsHasStr.Invoke(traitsComp, new object[] { ReadTraitId(trObj) });
                            if (!has) AddTraitToLiveDupe(mi, traitsComp, trObj);
                        }
                    }
                }
            }

            RefreshDuplicantUiScreens(mi);
            return "OK applied_live:" + instId.ToString(CultureInfo.InvariantCulture) + "|" + dupeName;
        }

        // ==================== M2-①：禁止人力运送 + 高效补给 ====================

        static void InitLogisticsReflection()
        {
            try
            {
                if (s_tComponents != null)
                    s_fCompBuildingCompletes = s_tComponents.GetField("BuildingCompletes", ALL);

                Type tCompHero = ResolveUnityType("UnityEngine.Component");
                if (tCompHero != null)
                    s_pCompGameObject = tCompHero.GetProperty("gameObject", ALL);
                Type tGo = ResolveUnityType("UnityEngine.GameObject");
                if (tGo != null)
                    s_mGoGetComponents = tGo.GetMethod("GetComponents", ALL, null, new Type[] { typeof(Type) }, null);
                if (s_tUnityObj != null)
                    s_mUnityGetInstId = s_tUnityObj.GetMethod("GetInstanceID", ALL, null, Type.EmptyTypes, null);

                if (s_tKPrefabId != null && s_tTag != null)
                    s_mKPrefabHasTag = s_tKPrefabId.GetMethod("HasTag", ALL, null, new Type[] { s_tTag }, null);

                Type tGameTags = s_asmCs.GetType("GameTags", false);
                if (tGameTags != null)
                {
                    FieldInfo fBaseMinion = tGameTags.GetField("BaseMinion", ALL);
                    if (fBaseMinion != null) s_tagBaseMinion = fBaseMinion.GetValue(null);
                }

                Type tGcp = s_asmCs.GetType("GlobalChoreProvider", false);
                if (tGcp != null)
                {
                    s_fGcpInstance = tGcp.GetField("Instance", ALL);
                    s_fGcpFetchMap = tGcp.GetField("fetchMap", ALL);
                }

                s_tChore = s_asmCs.GetType("Chore", false);
                s_tStdChoreBase = s_asmCs.GetType("StandardChoreBase", false);
                s_tFetchChore = s_asmCs.GetType("FetchChore", false);
                s_tChoreType = s_asmCs.GetType("ChoreType", false);
                s_tChorePreconds = s_asmCs.GetType("ChorePreconditions", false);
                s_tChoreDriver = s_asmCs.GetType("ChoreDriver", false);
                s_tPrioritySetting = s_asmCs.GetType("PrioritySetting", false);
                if (s_tChore != null)
                {
                    s_tChorePrecondInst = s_tChore.GetNestedType("PreconditionInstance", ALL);
                    s_tChorePrecond = s_tChore.GetNestedType("Precondition", ALL);
                    s_fChoreMasterPri = s_tChore.GetField("masterPriority", ALL);
                }
                if (s_tStdChoreBase != null)
                {
                    s_mChoreGetId = s_tStdChoreBase.GetMethod("get_id", ALL, null, Type.EmptyTypes, null);
                    s_mChoreGetType = s_tStdChoreBase.GetMethod("get_choreType", ALL, null, Type.EmptyTypes, null);
                    s_mChoreGetDriver = s_tStdChoreBase.GetMethod("get_driver", ALL, null, Type.EmptyTypes, null);
                    s_mChoreGetPriMod = s_tStdChoreBase.GetMethod("get_priorityMod", ALL, null, Type.EmptyTypes, null);
                    s_mChoreSetPriMod = s_tStdChoreBase.GetMethod("SetPriorityMod", ALL, null, new Type[] { typeof(int) }, null);
                    if (s_tChorePrecond != null)
                        s_mChoreAddPrecond = s_tStdChoreBase.GetMethod("AddPrecondition", ALL, null, new Type[] { s_tChorePrecond, typeof(object) }, null);
                    s_mChoreCancel = s_tStdChoreBase.GetMethod("Cancel", ALL, null, new Type[] { typeof(string) }, null);
                    s_fChorePreconds = s_tStdChoreBase.GetField("preconditions", ALL);
                    s_fChorePrecondsDirty = s_tStdChoreBase.GetField("arePreconditionsDirty", ALL);
                }
                if (s_tFetchChore != null)
                {
                    s_mFetchGetDest = s_tFetchChore.GetMethod("get_destination", ALL, null, Type.EmptyTypes, null);
                    s_mFetchGetAmt = s_tFetchChore.GetMethod("get_amount", ALL, null, Type.EmptyTypes, null);
                    s_mFetchGetOrigAmt = s_tFetchChore.GetMethod("get_originalAmount", ALL, null, Type.EmptyTypes, null);
                    s_fFetchTagsHash = s_tFetchChore.GetField("tagsHash", ALL);
                }
                if (s_tChorePreconds != null)
                {
                    s_mCpcGetInstance = s_tChorePreconds.GetMethod("get_instance", ALL, null, Type.EmptyTypes, null);
                    s_fCpcInstField = s_tChorePreconds.GetField("_instance", ALL);
                    s_fCpcDoesntHaveTag = s_tChorePreconds.GetField("DoesntHaveTag", ALL);
                }
                if (s_tChorePrecondInst != null)
                {
                    s_fCpiCond = s_tChorePrecondInst.GetField("condition", ALL);
                    s_fCpiData = s_tChorePrecondInst.GetField("data", ALL);
                }
                if (s_tChorePrecond != null)
                    s_fCpId = s_tChorePrecond.GetField("id", ALL);
                Type tPriClass = s_asmCs.GetType("PriorityScreen+PriorityClass", false) ?? s_asmCs.GetType("PriorityClass", false);
                if (s_tPrioritySetting != null)
                {
                    s_fPriClass = s_tPrioritySetting.GetField("priority_class", ALL);
                    s_fPriValue = s_tPrioritySetting.GetField("priority_value", ALL);
                    if (tPriClass != null)
                        s_cPriSetting = s_tPrioritySetting.GetConstructor(ALL, null, new Type[] { tPriClass, typeof(int) }, null);
                }
                if (tPriClass != null)
                {
                    try { s_topPriorityEnumVal = Enum.Parse(tPriClass, "topPriority", true); } catch { }
                    try { s_basicPriorityEnumVal = Enum.Parse(tPriClass, "basic", true); } catch { }
                }
                if (s_tChoreType != null)
                    s_fResId = FindFieldChain(s_tChoreType, "Id");
                if (s_tChoreDriver != null)
                    s_mDriverStopChore = s_tChoreDriver.GetMethod("StopChore", ALL, null, Type.EmptyTypes, null);

                s_tSolidTransferArm = s_asmCs.GetType("SolidTransferArm", false);
                if (s_tSolidTransferArm != null)
                {
                    s_fArmOp = s_tSolidTransferArm.GetField("operational", ALL);
                    s_fArmStorage = s_tSolidTransferArm.GetField("storage", ALL);
                    s_fArmRange = s_tSolidTransferArm.GetField("pickupRange", ALL);
                    s_fArmCarryWeight = s_tSolidTransferArm.GetField("max_carry_weight", ALL);
                    s_fArmTurnRate = s_tSolidTransferArm.GetField("turn_rate", ALL);
                    s_mArmIsReachable = s_tSolidTransferArm.GetMethod("IsCellReachable", ALL, null, new Type[] { typeof(int) }, null);
                }
                s_tOperational = s_asmCs.GetType("Operational", false);
                if (s_tOperational != null)
                    s_mOpIsOperational = s_tOperational.GetMethod("get_IsOperational", ALL, null, Type.EmptyTypes, null);

                s_tStorage = s_asmCs.GetType("Storage", false);
                if (s_tStorage != null)
                {
                    s_fStorageCapKg = s_tStorage.GetField("capacityKg", ALL);
                    s_fStorageAllowRemoval = s_tStorage.GetField("allowItemRemoval", ALL);
                    s_mStorageCap = s_tStorage.GetMethod("Capacity", ALL, null, Type.EmptyTypes, null);
                    s_mStorageMass = s_tStorage.GetMethod("MassStored", ALL, null, Type.EmptyTypes, null);
                    s_mStorageRemaining = s_tStorage.GetMethod("RemainingCapacity", ALL, null, Type.EmptyTypes, null);
                    if (s_tTag != null)
                        s_mStorageGetAvailTag = s_tStorage.GetMethod("GetMassAvailable", ALL, null, new Type[] { s_tTag }, null);
                    if (tGo != null)
                        s_mStorageStore5 = s_tStorage.GetMethod("Store", ALL, null, new Type[] { tGo, typeof(bool), typeof(bool), typeof(bool), typeof(bool) }, null);
                    if (s_tSimHashes != null)
                    {
                        Type[] addSig = new Type[] { s_tSimHashes, typeof(float), typeof(float), typeof(byte), typeof(int), typeof(bool), typeof(bool) };
                        s_mStorageAddOre = s_tStorage.GetMethod("AddOre", ALL, null, addSig, null);
                        s_mStorageAddLiquid = s_tStorage.GetMethod("AddLiquid", ALL, null, addSig, null);
                        s_mStorageAddGasChunk = s_tStorage.GetMethod("AddGasChunk", ALL, null, addSig, null);
                    }
                }

                s_tManualDelivery = s_asmCs.GetType("ManualDeliveryKG", false);
                if (s_tManualDelivery != null)
                {
                    s_fMdStorage = s_tManualDelivery.GetField("storage", ALL);
                    s_fMdReqTag = s_tManualDelivery.GetField("requestedItemTag", ALL);
                    s_fMdForbiddenTags = s_tManualDelivery.GetField("forbiddenTags", ALL);
                    s_fMdCapacity = s_tManualDelivery.GetField("capacity", ALL);
                    s_fMdRefillMass = s_tManualDelivery.GetField("refillMass", ALL);
                    s_fMdMinMass = s_tManualDelivery.GetField("MinimumMass", ALL);
                    s_fMdRoundInt = s_tManualDelivery.GetField("RoundFetchAmountToInt", ALL);
                    s_fMdFillToCap = s_tManualDelivery.GetField("FillToCapacity", ALL);
                    s_fMdPaused = s_tManualDelivery.GetField("paused", ALL);
                    s_fMdUserPaused = s_tManualDelivery.GetField("userPaused", ALL);
                    s_fMdFetchList = s_tManualDelivery.GetField("fetchList", ALL);
                    s_fMdOperational = s_tManualDelivery.GetField("operational", ALL);
                    s_mMdMassStored = s_tManualDelivery.GetMethod("get_MassStored", ALL, null, Type.EmptyTypes, null);
                    s_mMdUpdateDeliveryState = s_tManualDelivery.GetMethod("UpdateDeliveryState", ALL, null, Type.EmptyTypes, null);
                    s_mMdAbortDelivery = s_tManualDelivery.GetMethod("AbortDelivery", ALL, null, new Type[] { typeof(string) }, null);
                }

                if (s_tPickupable != null)
                {
                    s_mPickupTake = s_tPickupable.GetMethod("Take", ALL, null, new Type[] { typeof(float) }, null);
                    s_mPickupUnreservedAmt = s_tPickupable.GetMethod("get_UnreservedAmount", ALL, null, Type.EmptyTypes, null);
                    s_pPickupIsEntombed = s_tPickupable.GetProperty("IsEntombed", ALL);
                    s_fPickupCleaningUp = s_tPickupable.GetField("cleaningUp", ALL);
                    s_fPickupKPrefabId = s_tPickupable.GetField("KPrefabID", ALL);
                }

                if (s_tTag != null)
                    s_pTagName = s_tTag.GetProperty("Name", ALL);
                if (s_tElementLoader != null && s_tTag != null)
                    s_mElemFindByTag = s_tElementLoader.GetMethod("FindElementByTag", ALL, null, new Type[] { s_tTag }, null);
                Type tElemMeta = s_asmCs.GetType("Element", false);
                if (tElemMeta != null)
                {
                    if (s_fElemId == null) s_fElemId = tElemMeta.GetField("id", ALL);
                    if (s_fElemState == null) s_fElemState = tElemMeta.GetField("state", ALL);
                    s_fElemLowTemp = tElemMeta.GetField("lowTemp", ALL);
                    s_fElemHighTemp = tElemMeta.GetField("highTemp", ALL);
                    if (s_tTag != null)
                        s_mElemHasTag = tElemMeta.GetMethod("HasTag", ALL, null, new Type[] { s_tTag }, null);
                }
                if (s_asmFp != null && s_tTag != null)
                {
                    Type tTagMgr = s_asmFp.GetType("TagManager", false);
                    if (tTagMgr != null)
                    {
                        MethodInfo m2 = tTagMgr.GetMethod("GetProperName", ALL, null, new Type[] { s_tTag, typeof(bool) }, null);
                        if (m2 != null) { s_mTagMgrProperName = m2; s_tagMgrProperNameHasStripArg = true; }
                        else { s_mTagMgrProperName = tTagMgr.GetMethod("GetProperName", ALL, null, new Type[] { s_tTag }, null); s_tagMgrProperNameHasStripArg = false; }
                    }
                }
                if (s_tAttrMod != null)
                {
                    s_fAttrModValue = s_tAttrMod.GetField("Value", ALL) ?? s_tAttrMod.GetField("<Value>k__BackingField", ALL);
                    s_pAttrModValue = s_tAttrMod.GetProperty("Value", ALL);
                }
                s_tConstructable = s_asmCs.GetType("Constructable", false);

                s_tFetchList2 = s_asmCs.GetType("FetchList2", false);
                if (s_tFetchList2 != null)
                    s_mFlIsComplete = s_tFetchList2.GetMethod("get_IsComplete", ALL, null, Type.EmptyTypes, null);
            }
            catch { }
        }

        static object GetDoesntHaveTagPrecond()
        {
            if (s_precondDoesntHaveTag != null) return s_precondDoesntHaveTag;
            try
            {
                object inst = null;
                if (s_mCpcGetInstance != null) inst = s_mCpcGetInstance.Invoke(null, null);
                else if (s_fCpcInstField != null) inst = s_fCpcInstField.GetValue(null);
                if (inst != null && s_fCpcDoesntHaveTag != null)
                    s_precondDoesntHaveTag = s_fCpcDoesntHaveTag.GetValue(inst);
            }
            catch { }
            return s_precondDoesntHaveTag;
        }

        static List<object> SnapshotActiveFetchChores()
        {
            List<object> list = new List<object>();
            if (s_fGcpInstance == null || s_fGcpFetchMap == null) return list;
            try
            {
                object gcp = s_fGcpInstance.GetValue(null);
                if (!IsUnityAlive(gcp)) return list;
                IDictionary map = s_fGcpFetchMap.GetValue(gcp) as IDictionary;
                if (map == null) return list;
                foreach (object val in map.Values)
                {
                    IList perWorld = val as IList;
                    if (perWorld == null) continue;
                    for (int i = 0; i < perWorld.Count; i++)
                    {
                        object fc = perWorld[i];
                        if (fc != null) list.Add(fc);
                    }
                }
            }
            catch { }
            return list;
        }

        static List<object> CollectOperationalArms()
        {
            List<object> arms = new List<object>();
            if (s_tSolidTransferArm == null || s_fCompBuildingCompletes == null || s_mGoGetComponents == null || s_pCompTransform == null)
                return arms;
            IList blds = GetComponentItems(s_fCompBuildingCompletes);
            if (blds == null) return arms;
            for (int i = 0; i < blds.Count; i++)
            {
                object b = blds[i];
                if (!IsUnityAlive(b)) continue;
                string pid = ReadPrefabName(b);
                if (!string.Equals(pid, "SolidTransferArm", StringComparison.OrdinalIgnoreCase)) continue;
                try
                {
                    object go = s_pCompGameObject != null ? s_pCompGameObject.GetValue(b, null) : null;
                    if (!IsUnityAlive(go)) continue;
                    Array arr = s_mGoGetComponents.Invoke(go, new object[] { s_tSolidTransferArm }) as Array;
                    if (arr == null || arr.Length == 0) continue;
                    object arm = arr.GetValue(0);
                    if (!IsUnityAlive(arm)) continue;
                    bool opOk = true;
                    if (s_fArmOp != null && s_mOpIsOperational != null)
                    {
                        object op = s_fArmOp.GetValue(arm);
                        opOk = IsUnityAlive(op) && (bool)s_mOpIsOperational.Invoke(op, null);
                    }
                    if (opOk) arms.Add(arm);
                }
                catch { }
            }
            return arms;
        }

        static bool IsCellCoveredByArms(int cell, List<object> arms)
        {
            if (cell < 0 || arms == null || arms.Count == 0 || s_mArmIsReachable == null) return false;
            for (int i = 0; i < arms.Count; i++)
            {
                try
                {
                    if ((bool)s_mArmIsReachable.Invoke(arms[i], new object[] { cell })) return true;
                }
                catch { }
            }
            return false;
        }

        static string ReadBuildingDisplayName(object compOrGo, string fallbackPrefabId)
        {
            if (IsUnityAlive(compOrGo) && s_tKSelectable != null && s_mKSelectGetName != null)
            {
                try
                {
                    object ksel = GetUnityComponent(compOrGo, s_tKSelectable);
                    if (IsUnityAlive(ksel))
                    {
                        string n = s_mKSelectGetName.Invoke(ksel, null) as string;
                        string clean = SanitizeProtoToken(n);
                        if (!string.IsNullOrEmpty(clean)) return clean;
                    }
                }
                catch { }
            }
            return SanitizeProtoToken(fallbackPrefabId);
        }

        static string ReadLogicEndpointName(object endpointObj, int cell, string fallbackLabel)
        {
            string nm = ReadBuildingDisplayName(endpointObj, "");
            if (!string.IsNullOrEmpty(nm)) return SanitizeFieldToken(nm);
            object go = ReadGridObjectAt(cell, s_layerBuilding)
                ?? ReadGridObjectAt(cell, s_layerLogicGate)
                ?? ReadGridObjectAt(cell, s_layerFoundation);
            if (IsUnityAlive(go))
            {
                string gn = ReadBuildingDisplayName(go, ReadPrefabName(go));
                if (!string.IsNullOrEmpty(gn)) return SanitizeFieldToken(gn);
            }
            return SanitizeFieldToken(fallbackLabel);
        }

        static bool IsDriverDuplicant(object driver)
        {
            if (!IsUnityAlive(driver) || s_tKPrefabId == null || s_mGetComponent == null || s_mKPrefabHasTag == null || s_tagBaseMinion == null)
                return false;
            try
            {
                object kpid = s_mGetComponent.Invoke(driver, new object[] { s_tKPrefabId });
                if (!IsUnityAlive(kpid)) return false;
                return (bool)s_mKPrefabHasTag.Invoke(kpid, new object[] { s_tagBaseMinion });
            }
            catch { return false; }
        }

        static bool HasBaseMinionNoManualPrecond(object chore)
        {
            if (chore == null || s_fChorePreconds == null || s_fCpiCond == null || s_fCpiData == null || s_fCpId == null || s_tagBaseMinion == null)
                return false;
            try
            {
                IList list = s_fChorePreconds.GetValue(chore) as IList;
                if (list == null) return false;
                lock (list)
                {
                    for (int i = 0; i < list.Count; i++)
                    {
                        object pi = list[i];
                        if (pi == null) continue;
                        object cond = s_fCpiCond.GetValue(pi);
                        if (cond == null) continue;
                        string id = s_fCpId.GetValue(cond) as string;
                        if (!string.Equals(id, "DoesntHaveTag", StringComparison.Ordinal)) continue;
                        object data = s_fCpiData.GetValue(pi);
                        if (data != null && data.Equals(s_tagBaseMinion)) return true;
                    }
                }
            }
            catch { }
            return false;
        }

        static bool EnsureBaseMinionNoManualPrecond(object chore)
        {
            if (HasBaseMinionNoManualPrecond(chore)) return false;
            object cond = GetDoesntHaveTagPrecond();
            if (cond == null || s_tagBaseMinion == null || s_mChoreAddPrecond == null) return false;
            try
            {
                s_mChoreAddPrecond.Invoke(chore, new object[] { cond, s_tagBaseMinion });
                return true;
            }
            catch { return false; }
        }

        static bool RemoveBaseMinionNoManualPrecond(object chore)
        {
            if (chore == null || s_fChorePreconds == null || s_fCpiCond == null || s_fCpiData == null || s_fCpId == null || s_tagBaseMinion == null)
                return false;
            try
            {
                IList list = s_fChorePreconds.GetValue(chore) as IList;
                if (list == null) return false;
                bool removed = false;
                lock (list)
                {
                    for (int i = list.Count - 1; i >= 0; i--)
                    {
                        object pi = list[i];
                        if (pi == null) continue;
                        object cond = s_fCpiCond.GetValue(pi);
                        if (cond == null) continue;
                        string id = s_fCpId.GetValue(cond) as string;
                        if (!string.Equals(id, "DoesntHaveTag", StringComparison.Ordinal)) continue;
                        object data = s_fCpiData.GetValue(pi);
                        if (data != null && data.Equals(s_tagBaseMinion))
                        {
                            list.RemoveAt(i);
                            removed = true;
                        }
                    }
                }
                if (removed && s_fChorePrecondsDirty != null)
                    s_fChorePrecondsDirty.SetValue(chore, true);
                return removed;
            }
            catch { return false; }
        }

        static void ReadGridDims(out int gridW, out int gridC)
        {
            gridW = s_fGridW != null ? (int)s_fGridW.GetValue(null) : 0;
            gridC = s_fGridC != null ? (int)s_fGridC.GetValue(null) : 0;
        }

        static void AppendRingEvent(List<string> buf, string line)
        {
            if (buf == null || string.IsNullOrEmpty(line)) return;
            buf.Insert(0, line);
            while (buf.Count > 80) buf.RemoveAt(buf.Count - 1);
        }

        static string CmdLogisticsBuildings()
        {
            if (s_fCompBuildingCompletes == null || s_mGoGetComponents == null)
                return "ERR no-building-api";
            IList blds = GetComponentItems(s_fCompBuildingCompletes);
            if (blds == null) return "OK buildings:0";

            List<object> arms = CollectOperationalArms();
            int gridW = 0, gridC = 0;
            ReadGridDims(out gridW, out gridC);

            Dictionary<string, int[]> statsById = new Dictionary<string, int[]>(StringComparer.OrdinalIgnoreCase);
            Dictionary<string, string> namesById = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

            for (int i = 0; i < blds.Count; i++)
            {
                object b = blds[i];
                if (!IsUnityAlive(b)) continue;
                string pid = ReadPrefabName(b);
                if (string.IsNullOrEmpty(pid)) continue;
                if (string.Equals(pid, "SolidTransferArm", StringComparison.OrdinalIgnoreCase)) continue;
                try
                {
                    object go = s_pCompGameObject != null ? s_pCompGameObject.GetValue(b, null) : null;
                    if (!IsUnityAlive(go)) continue;

                    bool hasMd = false;
                    if (s_tManualDelivery != null)
                    {
                        Array mds = s_mGoGetComponents.Invoke(go, new object[] { s_tManualDelivery }) as Array;
                        if (mds != null && mds.Length > 0) hasMd = true;
                    }
                    bool hasSt = false;
                    if (s_tStorage != null)
                    {
                        Array sts = s_mGoGetComponents.Invoke(go, new object[] { s_tStorage }) as Array;
                        if (sts != null && sts.Length > 0) hasSt = true;
                    }
                    if (!hasMd && !hasSt) continue;

                    int cell = ReadObjCell(b, gridW, gridC);
                    bool covered = IsCellCoveredByArms(cell, arms);

                    int[] acc;
                    if (!statsById.TryGetValue(pid, out acc))
                    {
                        acc = new int[4];
                        statsById[pid] = acc;
                        namesById[pid] = ReadBuildingDisplayName(b, pid);
                    }
                    acc[0]++;
                    if (hasMd) acc[1] = 1;
                    if (hasSt) acc[2] = 1;
                    if (covered) acc[3]++;
                }
                catch { }
            }

            List<string> keys = new List<string>(statsById.Keys);
            keys.Sort(StringComparer.OrdinalIgnoreCase);
            StringBuilder sb = new StringBuilder();
            sb.Append("OK buildings:").Append(keys.Count.ToString(CultureInfo.InvariantCulture));
            for (int i = 0; i < keys.Count; i++)
            {
                string pid = keys[i];
                int[] acc = statsById[pid];
                sb.Append('\n')
                    .Append(pid).Append('|')
                    .Append(namesById[pid]).Append('|')
                    .Append(acc[0].ToString(CultureInfo.InvariantCulture)).Append('|')
                    .Append(acc[1].ToString(CultureInfo.InvariantCulture)).Append('|')
                    .Append(acc[2].ToString(CultureInfo.InvariantCulture)).Append('|')
                    .Append(acc[3].ToString(CultureInfo.InvariantCulture));
            }
            return sb.ToString();
        }

        static Dictionary<string, string> ParseBase64Kv(string b64)
        {
            Dictionary<string, string> map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            byte[] raw = Convert.FromBase64String((b64 ?? "").Trim());
            string txt = Encoding.UTF8.GetString(raw);
            string[] lines = txt.Split(new char[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            for (int i = 0; i < lines.Length; i++)
            {
                int eq = lines[i].IndexOf('=');
                if (eq <= 0) continue;
                map[lines[i].Substring(0, eq).Trim()] = lines[i].Substring(eq + 1).Trim();
            }
            return map;
        }

        static void ParseCsvSet(string csv, HashSet<string> target)
        {
            target.Clear();
            if (string.IsNullOrEmpty(csv)) return;
            string[] parts = csv.Split(new char[] { ',' }, StringSplitOptions.RemoveEmptyEntries);
            for (int i = 0; i < parts.Length; i++)
            {
                string t = parts[i].Trim();
                if (t.Length > 0) target.Add(t);
            }
        }

        static string CmdNoManualSet(string b64)
        {
            try
            {
                Dictionary<string, string> kv = ParseBase64Kv(b64);
                string v;
                s_noManualEnabled = kv.TryGetValue("enabled", out v) && v == "1";
                s_noManualSweeperOnly = !kv.TryGetValue("sweeperOnly", out v) || v == "1";
                s_noManualProtectUrgent = !kv.TryGetValue("protectUrgent", out v) || v == "1";
                s_noManualCancelActive = !kv.TryGetValue("cancelActive", out v) || v == "1";
                s_noManualBlockAll = kv.TryGetValue("blockAll", out v) && v == "1";
                ParseCsvSet(kv.TryGetValue("blocked", out v) ? v : "", s_noManualBlocked);
                ParseCsvSet(kv.TryGetValue("whitelist", out v) ? v : "", s_noManualWhitelist);

                if (s_noManualEnabled) TickNoManualDelivery();
                else RestoreNoManualDelivery();

                return string.Format(CultureInfo.InvariantCulture, "OK nomanual:{0}|blocked:{1}|arms:{2}",
                    s_noManualEnabled ? 1 : 0, s_nmStatBlockedChores, s_nmStatOperationalArms);
            }
            catch (Exception ex)
            {
                return "ERR nomanual-set:" + SanitizeProtoToken(ex.Message);
            }
        }

        static void TickNoManualDelivery()
        {
            if (!s_noManualEnabled) return;
            List<object> chores = SnapshotActiveFetchChores();
            List<object> arms = CollectOperationalArms();
            s_nmStatOperationalArms = arms.Count;

            int gridW = 0, gridC = 0;
            ReadGridDims(out gridW, out gridC);

            int blockedCount = 0;
            int whiteSkipped = 0;
            HashSet<int> activeBlockedIds = new HashSet<int>();

            for (int i = 0; i < chores.Count; i++)
            {
                object chore = chores[i];
                if (chore == null) continue;
                int choreId = 0;
                try { if (s_mChoreGetId != null) choreId = (int)s_mChoreGetId.Invoke(chore, null); } catch { }

                object dest = null;
                try { if (s_mFetchGetDest != null) dest = s_mFetchGetDest.Invoke(chore, null); } catch { }
                if (!IsUnityAlive(dest)) continue;

                string pid = ReadPrefabName(dest);
                if (string.IsNullOrEmpty(pid)) continue;

                string choreTypeId = "";
                try
                {
                    object ct = s_mChoreGetType != null ? s_mChoreGetType.Invoke(chore, null) : null;
                    if (ct != null && s_fResId != null) choreTypeId = s_fResId.GetValue(ct) as string ?? "";
                }
                catch { }

                bool isEmergency = false;
                if (s_noManualProtectUrgent)
                {
                    if (s_urgentChoreTypes.Contains(choreTypeId)) isEmergency = true;
                    else if (s_fChoreMasterPri != null && s_fPriClass != null && s_topPriorityEnumVal != null)
                    {
                        try
                        {
                            object ps = s_fChoreMasterPri.GetValue(chore);
                            object pc = ps != null ? s_fPriClass.GetValue(ps) : null;
                            if (pc != null && pc.Equals(s_topPriorityEnumVal)) isEmergency = true;
                        }
                        catch { }
                    }
                }

                bool whitelisted = s_noManualWhitelist.Contains(pid);
                if (whitelisted) whiteSkipped++;

                bool ruleMatches = !whitelisted && !isEmergency && (s_noManualBlockAll || s_noManualBlocked.Contains(pid));
                bool sweeperCovered = true;
                int destCell = -1;
                if (ruleMatches && s_noManualSweeperOnly)
                {
                    destCell = ReadObjCell(dest, gridW, gridC);
                    sweeperCovered = IsCellCoveredByArms(destCell, arms);
                }

                bool shouldBlock = ruleMatches && sweeperCovered;
                if (shouldBlock)
                {
                    bool addedNow = EnsureBaseMinionNoManualPrecond(chore);
                    blockedCount++;
                    if (choreId != 0) activeBlockedIds.Add(choreId);

                    bool canceledDriver = false;
                    if (s_noManualCancelActive && s_mChoreGetDriver != null && s_mDriverStopChore != null)
                    {
                        try
                        {
                            object drv = s_mChoreGetDriver.Invoke(chore, null);
                            if (IsUnityAlive(drv) && IsDriverDuplicant(drv))
                            {
                                s_mDriverStopChore.Invoke(drv, null);
                                s_nmStatCanceledDupes++;
                                canceledDriver = true;
                            }
                        }
                        catch { }
                    }

                    if (addedNow || canceledDriver)
                    {
                        if (destCell < 0) destCell = ReadObjCell(dest, gridW, gridC);
                        int cx = (gridW > 0 && destCell >= 0) ? (destCell % gridW) : -1;
                        int cy = (gridW > 0 && destCell >= 0) ? (destCell / gridW) : -1;
                        string bName = ReadBuildingDisplayName(dest, pid);
                        string act = canceledDriver ? "中止手工并改由机械臂" : "仅允许机械臂";
                        string reason = s_noManualBlockAll
                            ? "全局禁止手搬（非白名单）"
                            : (s_noManualSweeperOnly ? "命中列表且在清扫器范围内" : "命中禁止手搬列表");
                        AppendRingEvent(s_noManualEvents, string.Format(CultureInfo.InvariantCulture,
                            "{0}|{1}|{2}|{3},{4}|{5}|{6}|{7}",
                            System.DateTime.Now.ToString("HH:mm:ss", CultureInfo.InvariantCulture),
                            pid, bName, cx, cy,
                            string.IsNullOrEmpty(choreTypeId) ? "Fetch" : choreTypeId,
                            act, reason));
                    }
                }
                else
                {
                    RemoveBaseMinionNoManualPrecond(chore);
                }
            }

            s_noManualBlockedChoreIds.Clear();
            foreach (int id in activeBlockedIds) s_noManualBlockedChoreIds.Add(id);
            s_nmStatBlockedChores = blockedCount;
            s_nmStatWhitelistSkipped = whiteSkipped;
        }

        static void RestoreNoManualDelivery()
        {
            List<object> chores = SnapshotActiveFetchChores();
            for (int i = 0; i < chores.Count; i++)
                RemoveBaseMinionNoManualPrecond(chores[i]);
            s_noManualBlockedChoreIds.Clear();
            s_nmStatBlockedChores = 0;
            s_nmStatWhitelistSkipped = 0;
        }

        static string CmdNoManualStatus()
        {
            StringBuilder sb = new StringBuilder();
            sb.AppendFormat(CultureInfo.InvariantCulture,
                "OK nomanual:{0}|blocked:{1}|canceled:{2}|white:{3}|arms:{4}|logs:{5}",
                s_noManualEnabled ? 1 : 0,
                s_nmStatBlockedChores,
                s_nmStatCanceledDupes,
                s_nmStatWhitelistSkipped,
                s_nmStatOperationalArms,
                s_noManualEvents.Count);
            for (int i = 0; i < s_noManualEvents.Count; i++)
                sb.Append('\n').Append(s_noManualEvents[i]);
            return sb.ToString();
        }

        static string ReadTagNameRaw(object tagObj)
        {
            if (tagObj == null) return "";
            try
            {
                if (s_pTagName != null)
                {
                    string n = s_pTagName.GetValue(tagObj, null) as string;
                    if (!string.IsNullOrEmpty(n)) return n;
                }
            }
            catch { }
            try { return tagObj.ToString() ?? ""; } catch { return ""; }
        }

        static string GetTagDisplayName(object tagObj)
        {
            string raw = ReadTagNameRaw(tagObj);
            if (string.IsNullOrEmpty(raw)) return "材料";
            string cached;
            if (s_tagDisplayCache.TryGetValue(raw, out cached)) return cached;
            string display = raw;
            if (s_mTagMgrProperName != null && tagObj != null)
            {
                try
                {
                    object r = s_tagMgrProperNameHasStripArg
                        ? s_mTagMgrProperName.Invoke(null, new object[] { tagObj, true })
                        : s_mTagMgrProperName.Invoke(null, new object[] { tagObj });
                    string rs = r as string;
                    if (!string.IsNullOrEmpty(rs)) display = rs;
                }
                catch { }
            }
            display = SanitizeProtoToken(CleanRichText(display));
            if (string.IsNullOrEmpty(display)) display = SanitizeProtoToken(raw);
            if (s_tagDisplayCache.Count < 400) s_tagDisplayCache[raw] = display;
            return display;
        }

        static string FormatEffHeader()
        {
            return string.Format(CultureInfo.InvariantCulture,
                "OK eff:{0}|preset:{1}|tuned:{2}|boosted:{3}|merged:{4}|arms:{5}|dupes:{6}|carry:{7}|magic:{8}|magicmode:{9}",
                s_effSupplyEnabled ? 1 : 0,
                SanitizeProtoToken(s_effPreset),
                s_effStatTunedMachines,
                s_effStatBoostedChores,
                s_effStatMergedTotal,
                s_effStatBoostedArms,
                s_effStatCarryDupes,
                s_effCarryBonusKg,
                s_effStatMagicRefills,
                s_effMagicMode);
        }

        static string CmdEffSupplySet(string b64)
        {
            try
            {
                Dictionary<string, string> kv = ParseBase64Kv(b64);
                string v;
                s_effSupplyEnabled = kv.TryGetValue("enabled", out v) && v == "1";
                if (kv.TryGetValue("preset", out v) && !string.IsNullOrEmpty(v))
                    s_effPreset = v.Trim().ToLowerInvariant();
                else if (string.IsNullOrEmpty(s_effPreset))
                    s_effPreset = "fast";

                int iv;
                if (kv.TryGetValue("capMult", out v) && int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out iv))
                    s_effCapMult = Math.Max(1, Math.Min(5, iv));
                if (kv.TryGetValue("refillPct", out v) && int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out iv))
                    s_effRefillPct = Math.Max(5, Math.Min(80, iv));
                if (kv.TryGetValue("fillFull", out v))
                    s_effFillFull = (v == "1");
                if (kv.TryGetValue("carryKg", out v) && int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out iv))
                    s_effCarryBonusKg = Math.Max(0, Math.Min(5000, iv));
                if (kv.TryGetValue("armRange", out v) && int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out iv))
                    s_effArmRangeBonus = Math.Max(0, Math.Min(6, iv));
                if (kv.TryGetValue("armWeight", out v) && int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out iv))
                    s_effArmWeightMult = Math.Max(1, Math.Min(5, iv));
                if (kv.TryGetValue("armSpeed", out v) && int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out iv))
                    s_effArmSpeedPct = Math.Max(100, Math.Min(300, iv));
                if (kv.TryGetValue("urgentBoost", out v))
                    s_effUrgentBoost = (v == "1");
                if (kv.TryGetValue("urgentPct", out v) && int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out iv))
                    s_effUrgentPct = Math.Max(5, Math.Min(50, iv));
                else if (kv.TryGetValue("lowPct", out v) && int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out iv))
                    s_effUrgentPct = Math.Max(5, Math.Min(50, iv));
                if (kv.TryGetValue("urgentPri", out v) && int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out iv))
                    s_effUrgentPri = Math.Max(6, Math.Min(9, iv));
                if (kv.TryGetValue("urgentCrit", out v))
                    s_effUrgentCriticalOnly = (v == "1");
                if (kv.TryGetValue("mergeDup", out v))
                    s_effMergeDup = (v == "1");
                if (kv.TryGetValue("magicMode", out v) && int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out iv))
                    s_effMagicMode = Math.Max(0, Math.Min(2, iv));
                ParseCsvSet(kv.TryGetValue("excluded", out v) ? v : "", s_effExcluded);

                if (s_effSupplyEnabled) TickEfficientSupply();
                else RestoreEfficientSupply();

                return FormatEffHeader();
            }
            catch (Exception ex)
            {
                return "ERR eff-set:" + SanitizeProtoToken(ex.Message);
            }
        }

        static void RestoreSingleDeliveryParam(SavedDeliveryState st)
        {
            if (st == null || !IsUnityAlive(st.Component)) return;
            try
            {
                if (s_fMdCapacity != null && st.OrigCapacity > 0f) s_fMdCapacity.SetValue(st.Component, st.OrigCapacity);
                if (s_fMdRefillMass != null) s_fMdRefillMass.SetValue(st.Component, st.OrigRefill);
                if (s_fMdMinMass != null) s_fMdMinMass.SetValue(st.Component, st.OrigMinMass);
                if (s_fMdFillToCap != null) s_fMdFillToCap.SetValue(st.Component, st.OrigFillToCap);
            }
            catch { }
        }

        static void RestoreSingleStorageCap(SavedStorageCapState sst)
        {
            if (sst == null || !IsUnityAlive(sst.Component) || s_fStorageCapKg == null) return;
            try { s_fStorageCapKg.SetValue(sst.Component, sst.OrigCapKg); } catch { }
        }

        static void RestoreSingleArm(SavedArmState ast)
        {
            if (ast == null || !IsUnityAlive(ast.Component)) return;
            try
            {
                if (s_fArmRange != null) s_fArmRange.SetValue(ast.Component, ast.OrigRange);
                if (s_fArmCarryWeight != null) s_fArmCarryWeight.SetValue(ast.Component, ast.OrigCarryWeight);
                if (s_fArmTurnRate != null) s_fArmTurnRate.SetValue(ast.Component, ast.OrigTurnRate);
                if (IsUnityAlive(ast.Storage) && s_fStorageCapKg != null && ast.OrigStorageCap > 0f)
                    s_fStorageCapKg.SetValue(ast.Storage, ast.OrigStorageCap);
            }
            catch { }
        }

        static void RestoreSingleChorePriority(SavedPriorityModState pst)
        {
            if (pst == null || !pst.CurrentlyBoosted || pst.Chore == null) return;
            try
            {
                if (s_fChoreMasterPri != null && pst.OrigMasterPriority != null)
                    s_fChoreMasterPri.SetValue(pst.Chore, pst.OrigMasterPriority);
                if (s_mChoreSetPriMod != null)
                    s_mChoreSetPriMod.Invoke(pst.Chore, new object[] { pst.OrigPriorityMod });
            }
            catch { }
            pst.CurrentlyBoosted = false;
            pst.BoostedPriLevel = 0;
        }

        static void ApplyCarryBonusToDupes(int bonusKg)
        {
            if (s_tModifiers == null || s_fModAttrs == null || s_mAttrsGet == null
                || s_fAttrInstMods == null || s_mAttrInstAdd == null || s_mAttrInstRemove == null
                || s_cAttrMod6 == null || s_fAttrModDesc == null)
            {
                s_effStatCarryDupes = 0;
                return;
            }
            IList minions = GetLiveMinions();
            if (minions == null)
            {
                s_effStatCarryDupes = 0;
                return;
            }
            int affected = 0;
            for (int i = 0; i < minions.Count; i++)
            {
                object mi = minions[i];
                if (!IsUnityAlive(mi)) continue;
                try
                {
                    object modComp = s_mGetComponent != null ? s_mGetComponent.Invoke(mi, new object[] { s_tModifiers }) : null;
                    if (!IsUnityAlive(modComp)) continue;
                    object attrs = s_fModAttrs.GetValue(modComp);
                    if (attrs == null) continue;
                    object ai = s_mAttrsGet.Invoke(attrs, new object[] { "CarryAmount" });
                    if (ai == null) continue;
                    List<object> mods = SnapshotAttributeModifiers(ai);

                    bool alreadyMatching = false;
                    List<object> toRemove = null;
                    for (int k = 0; k < mods.Count; k++)
                    {
                        object m = mods[k];
                        if (m == null) continue;
                        string desc = s_fAttrModDesc.GetValue(m) as string;
                        if (!string.Equals(desc, "TrainerEffCarry", StringComparison.Ordinal)) continue;
                        if (bonusKg > 0 && !alreadyMatching)
                        {
                            float curVal = float.NaN;
                            try
                            {
                                if (s_fAttrModValue != null) curVal = Convert.ToSingle(s_fAttrModValue.GetValue(m), CultureInfo.InvariantCulture);
                                else if (s_pAttrModValue != null) curVal = Convert.ToSingle(s_pAttrModValue.GetValue(m, null), CultureInfo.InvariantCulture);
                            }
                            catch { }
                            if (Math.Abs(curVal - (float)bonusKg) < 0.01f)
                            {
                                alreadyMatching = true;
                                continue;
                            }
                        }
                        if (toRemove == null) toRemove = new List<object>(1);
                        toRemove.Add(m);
                    }
                    if (toRemove != null)
                    {
                        for (int r = 0; r < toRemove.Count; r++)
                            s_mAttrInstRemove.Invoke(ai, new object[] { toRemove[r] });
                    }
                    if (bonusKg > 0)
                    {
                        if (!alreadyMatching)
                        {
                            object newMod = s_cAttrMod6.Invoke(new object[] { "CarryAmount", (float)bonusKg, "TrainerEffCarry", false, false, true });
                            s_mAttrInstAdd.Invoke(ai, new object[] { newMod });
                        }
                        affected++;
                    }
                }
                catch { }
            }
            s_effStatCarryDupes = affected;
        }

        static void ApplyArmBoosts(IList blds)
        {
            bool wantBoost = (s_effArmRangeBonus > 0 || s_effArmWeightMult > 1 || s_effArmSpeedPct > 100);
            if (!wantBoost)
            {
                foreach (SavedArmState ast in s_origArmParams.Values) RestoreSingleArm(ast);
                s_origArmParams.Clear();
                s_effStatBoostedArms = 0;
                return;
            }
            if (blds == null || s_tSolidTransferArm == null || s_mGoGetComponents == null || s_mUnityGetInstId == null)
            {
                s_effStatBoostedArms = 0;
                return;
            }
            int boosted = 0;
            HashSet<int> aliveArms = new HashSet<int>();
            for (int i = 0; i < blds.Count; i++)
            {
                object b = blds[i];
                if (!IsUnityAlive(b)) continue;
                if (!string.Equals(ReadPrefabName(b), "SolidTransferArm", StringComparison.OrdinalIgnoreCase)) continue;
                try
                {
                    object go = s_pCompGameObject != null ? s_pCompGameObject.GetValue(b, null) : null;
                    if (!IsUnityAlive(go)) continue;
                    Array arr = s_mGoGetComponents.Invoke(go, new object[] { s_tSolidTransferArm }) as Array;
                    if (arr == null || arr.Length == 0) continue;
                    object arm = arr.GetValue(0);
                    if (!IsUnityAlive(arm)) continue;
                    int aid = (int)s_mUnityGetInstId.Invoke(arm, null);
                    aliveArms.Add(aid);

                    SavedArmState ast;
                    if (!s_origArmParams.TryGetValue(aid, out ast))
                    {
                        object stObj = s_fArmStorage != null ? s_fArmStorage.GetValue(arm) : null;
                        ast = new SavedArmState
                        {
                            Component = arm,
                            Storage = stObj,
                            OrigRange = s_fArmRange != null ? Convert.ToInt32(s_fArmRange.GetValue(arm), CultureInfo.InvariantCulture) : 4,
                            OrigCarryWeight = s_fArmCarryWeight != null ? Convert.ToSingle(s_fArmCarryWeight.GetValue(arm), CultureInfo.InvariantCulture) : 1000f,
                            OrigTurnRate = s_fArmTurnRate != null ? Convert.ToSingle(s_fArmTurnRate.GetValue(arm), CultureInfo.InvariantCulture) : 360f,
                            OrigStorageCap = (IsUnityAlive(stObj) && s_fStorageCapKg != null) ? Convert.ToSingle(s_fStorageCapKg.GetValue(stObj), CultureInfo.InvariantCulture) : 0f
                        };
                        s_origArmParams[aid] = ast;
                    }

                    int newRange = Math.Max(1, Math.Min(10, ast.OrigRange + s_effArmRangeBonus));
                    float newWeight = Math.Max(1f, ast.OrigCarryWeight * s_effArmWeightMult);
                    float newTurn = Math.Max(60f, ast.OrigTurnRate * (s_effArmSpeedPct / 100f));
                    if (s_fArmRange != null) s_fArmRange.SetValue(arm, newRange);
                    if (s_fArmCarryWeight != null) s_fArmCarryWeight.SetValue(arm, newWeight);
                    if (s_fArmTurnRate != null) s_fArmTurnRate.SetValue(arm, newTurn);
                    if (IsUnityAlive(ast.Storage) && s_fStorageCapKg != null && ast.OrigStorageCap > 0f && s_effArmWeightMult > 1)
                    {
                        float targetStCap = Math.Max(ast.OrigStorageCap * s_effArmWeightMult, newWeight);
                        s_fStorageCapKg.SetValue(ast.Storage, targetStCap);
                    }
                    boosted++;
                }
                catch { }
            }
            List<int> deadArms = new List<int>();
            foreach (int aid in s_origArmParams.Keys)
                if (!aliveArms.Contains(aid)) deadArms.Add(aid);
            for (int i = 0; i < deadArms.Count; i++) s_origArmParams.Remove(deadArms[i]);
            s_effStatBoostedArms = boosted;
        }

        static object ResolveElementForTag(object reqTag)
        {
            if (reqTag == null || s_fElemId == null) return null;
            if (s_mElemFindByTag != null)
            {
                try
                {
                    object direct = s_mElemFindByTag.Invoke(null, new object[] { reqTag });
                    if (direct != null) return direct;
                }
                catch { }
            }
            string tn = ReadTagNameRaw(reqTag);
            string fallbackElemId = null;
            if (string.Equals(tn, "Filter", StringComparison.OrdinalIgnoreCase)) fallbackElemId = "Sand";
            else if (string.Equals(tn, "RefinedMetal", StringComparison.OrdinalIgnoreCase)) fallbackElemId = "Copper";
            else if (string.Equals(tn, "Metal", StringComparison.OrdinalIgnoreCase)) fallbackElemId = "CopperOre";
            else if (string.Equals(tn, "BuildableRaw", StringComparison.OrdinalIgnoreCase)) fallbackElemId = "SandStone";
            else if (string.Equals(tn, "CombustibleSolid", StringComparison.OrdinalIgnoreCase)) fallbackElemId = "Carbon";
            else if (string.Equals(tn, "CultivableSoil", StringComparison.OrdinalIgnoreCase)) fallbackElemId = "Dirt";
            else if (string.Equals(tn, "IceOre", StringComparison.OrdinalIgnoreCase)) fallbackElemId = "Ice";
            else if (string.Equals(tn, "BleachStone", StringComparison.OrdinalIgnoreCase)) fallbackElemId = "BleachStone";
            else if (string.Equals(tn, "Algae", StringComparison.OrdinalIgnoreCase)) fallbackElemId = "Algae";

            IList elems = s_fElements != null ? (s_fElements.GetValue(null) as IList) : null;
            if (elems == null) return null;
            if (!string.IsNullOrEmpty(fallbackElemId))
            {
                for (int i = 0; i < elems.Count; i++)
                {
                    object e = elems[i];
                    if (e == null) continue;
                    try
                    {
                        object eid = s_fElemId.GetValue(e);
                        if (eid != null && string.Equals(eid.ToString(), fallbackElemId, StringComparison.OrdinalIgnoreCase))
                            return e;
                    }
                    catch { }
                }
            }
            if (s_mElemHasTag != null)
            {
                for (int i = 0; i < elems.Count; i++)
                {
                    object e = elems[i];
                    if (e == null) continue;
                    try
                    {
                        if ((bool)s_mElemHasTag.Invoke(e, new object[] { reqTag })) return e;
                    }
                    catch { }
                }
            }
            return null;
        }

        static bool IsPickupForbidden(object kpid, Array forbiddenTags)
        {
            if (kpid == null || forbiddenTags == null || forbiddenTags.Length == 0 || s_mKPrefabHasTag == null) return false;
            for (int i = 0; i < forbiddenTags.Length; i++)
            {
                object ft = forbiddenTags.GetValue(i);
                if (ft == null) continue;
                try
                {
                    if ((bool)s_mKPrefabHasTag.Invoke(kpid, new object[] { ft })) return true;
                }
                catch { }
            }
            return false;
        }

        static bool IsSafeSourcePickup(object p, int targetWorldId, byte[] worldIdx, int gridW, int gridC)
        {
            if (!IsUnityAlive(p)) return false;
            try
            {
                if (s_pPickupWasAbsorbed != null && (bool)s_pPickupWasAbsorbed.GetValue(p, null)) return false;
                if (s_fPickupCleaningUp != null && (bool)s_fPickupCleaningUp.GetValue(p)) return false;
                if (s_pPickupIsEntombed != null && (bool)s_pPickupIsEntombed.GetValue(p, null)) return false;
                object srcSt = s_pPickupStorage != null ? s_pPickupStorage.GetValue(p, null) : null;
                if (IsUnityAlive(srcSt))
                {
                    string srcPid = ReadPrefabName(srcSt);
                    if (string.IsNullOrEmpty(srcPid) || !s_effSafeSourceContainers.Contains(srcPid))
                        return false;
                    if (s_fStorageAllowRemoval != null && !(bool)s_fStorageAllowRemoval.GetValue(srcSt))
                        return false;
                }
                if (targetWorldId >= 0 && worldIdx != null && gridW > 0 && gridC > 0)
                {
                    int srcCell = ReadObjCell(p, gridW, gridC);
                    if (srcCell < 0 || srcCell >= worldIdx.Length || worldIdx[srcCell] != targetWorldId)
                        return false;
                }
                return true;
            }
            catch { return false; }
        }

        static float MagicRefillMachine(
            object md,
            object mdStorage,
            object reqTag,
            float targetCap,
            bool allowSpawn,
            List<object> cachedPickups,
            byte[] worldIdx,
            int gridW,
            int gridC,
            out string methodLabel)
        {
            methodLabel = "";
            if (!IsUnityAlive(md) || !IsUnityAlive(mdStorage) || reqTag == null || s_mMdMassStored == null) return 0f;
            float before = 0f;
            try { before = Convert.ToSingle(s_mMdMassStored.Invoke(md, null), CultureInfo.InvariantCulture); } catch { return 0f; }
            float need = targetCap - before;
            if (s_mStorageRemaining != null)
            {
                try
                {
                    float rem = Convert.ToSingle(s_mStorageRemaining.Invoke(mdStorage, null), CultureInfo.InvariantCulture);
                    if (rem < need) need = rem;
                }
                catch { }
            }
            if (need <= 0.25f) return 0f;

            bool usedTeleport = false;
            bool usedSpawn = false;
            Array forbiddenTags = s_fMdForbiddenTags != null ? (s_fMdForbiddenTags.GetValue(md) as Array) : null;
            int destCell = ReadObjCell(mdStorage, gridW, gridC);
            int destWorld = (worldIdx != null && destCell >= 0 && destCell < worldIdx.Length) ? (int)worldIdx[destCell] : -1;
            int destStId = s_mUnityGetInstId != null ? (int)s_mUnityGetInstId.Invoke(mdStorage, null) : 0;

            // Phase 1: Teleport unreserved matching real material from ground / safe containers on same planet
            if (need > 0.25f && cachedPickups != null && s_mPickupTake != null && s_mStorageStore5 != null && s_mKPrefabHasTag != null)
            {
                for (int i = 0; i < cachedPickups.Count && need > 0.25f; i++)
                {
                    object p = cachedPickups[i];
                    if (!IsSafeSourcePickup(p, destWorld, worldIdx, gridW, gridC)) continue;
                    try
                    {
                        object srcSt = s_pPickupStorage != null ? s_pPickupStorage.GetValue(p, null) : null;
                        if (IsUnityAlive(srcSt) && destStId != 0 && s_mUnityGetInstId != null && (int)s_mUnityGetInstId.Invoke(srcSt, null) == destStId)
                            continue;
                        object kpid = s_fPickupKPrefabId != null ? s_fPickupKPrefabId.GetValue(p) : null;
                        if (!IsUnityAlive(kpid) && s_tKPrefabId != null && s_mGetComponent != null)
                            kpid = s_mGetComponent.Invoke(p, new object[] { s_tKPrefabId });
                        if (!IsUnityAlive(kpid)) continue;
                        if (!(bool)s_mKPrefabHasTag.Invoke(kpid, new object[] { reqTag })) continue;
                        if (IsPickupForbidden(kpid, forbiddenTags)) continue;

                        float unres = s_mPickupUnreservedAmt != null
                            ? Convert.ToSingle(s_mPickupUnreservedAmt.Invoke(p, null), CultureInfo.InvariantCulture)
                            : 0f;
                        if (unres <= 0.05f) continue;

                        float takeAmt = Math.Min(need, unres);
                        object taken = s_mPickupTake.Invoke(p, new object[] { takeAmt });
                        if (!IsUnityAlive(taken)) continue;
                        object takenGo = s_pCompGameObject != null ? s_pCompGameObject.GetValue(taken, null) : null;
                        if (!IsUnityAlive(takenGo)) continue;
                        s_mStorageStore5.Invoke(mdStorage, new object[] { takenGo, true, false, true, false });
                        usedTeleport = true;
                        need -= takeAmt;
                    }
                    catch { }
                }
            }

            float afterPhase1 = before;
            try { afterPhase1 = Convert.ToSingle(s_mMdMassStored.Invoke(md, null), CultureInfo.InvariantCulture); } catch { }
            float remNeed = targetCap - afterPhase1;
            if (s_mStorageRemaining != null)
            {
                try
                {
                    float rem = Convert.ToSingle(s_mStorageRemaining.Invoke(mdStorage, null), CultureInfo.InvariantCulture);
                    if (rem < remNeed) remNeed = rem;
                }
                catch { }
            }

            // Phase 2: Spawn element directly when allowed (magicMode == 2 or explicit refill button)
            if (allowSpawn && remNeed > 0.25f)
            {
                object elem = ResolveElementForTag(reqTag);
                if (elem != null && s_fElemId != null && s_fElemState != null)
                {
                    try
                    {
                        object elemIdVal = s_fElemId.GetValue(elem);
                        int phase = Convert.ToInt32(s_fElemState.GetValue(elem), CultureInfo.InvariantCulture) & 3;
                        float loT = s_fElemLowTemp != null ? Convert.ToSingle(s_fElemLowTemp.GetValue(elem), CultureInfo.InvariantCulture) : 200f;
                        float hiT = s_fElemHighTemp != null ? Convert.ToSingle(s_fElemHighTemp.GetValue(elem), CultureInfo.InvariantCulture) : 400f;
                        float safeTemp = 295.15f;
                        if (hiT > loT + 35f) safeTemp = Math.Max(loT + 15f, Math.Min(hiT - 15f, 295.15f));
                        else if (hiT > loT) safeTemp = (loT + hiT) * 0.5f;

                        MethodInfo addM = null;
                        if (phase == 3) addM = s_mStorageAddOre;
                        else if (phase == 2) addM = s_mStorageAddLiquid;
                        else if (phase == 1) addM = s_mStorageAddGasChunk;
                        if (addM != null && elemIdVal != null)
                        {
                            addM.Invoke(mdStorage, new object[] { elemIdVal, remNeed, safeTemp, (byte)255, 0, false, false });
                            usedSpawn = true;
                        }
                    }
                    catch { }
                }
            }

            float after = before;
            try { after = Convert.ToSingle(s_mMdMassStored.Invoke(md, null), CultureInfo.InvariantCulture); } catch { }
            float added = after - before;
            if (added > 0.05f || usedTeleport || usedSpawn)
            {
                try
                {
                    if (s_mMdUpdateDeliveryState != null) s_mMdUpdateDeliveryState.Invoke(md, null);
                    if (after >= targetCap - 0.5f && s_mMdAbortDelivery != null && s_fMdFetchList != null)
                    {
                        if (s_fMdFetchList.GetValue(md) != null)
                            s_mMdAbortDelivery.Invoke(md, new object[] { "TrainerMagicRefill" });
                    }
                }
                catch { }
                if (usedTeleport && usedSpawn) methodLabel = "传送+生成";
                else if (usedSpawn) methodLabel = "直接生成";
                else methodLabel = "库存传送";
            }
            return added > 0f ? added : 0f;
        }

        static bool IsDeliveryPaused(object md)
        {
            if (md == null) return false;
            try
            {
                if (s_fMdUserPaused != null && (bool)s_fMdUserPaused.GetValue(md)) return true;
                if (s_fMdPaused != null && (bool)s_fMdPaused.GetValue(md)) return true;
            }
            catch { }
            return false;
        }

        static string CmdEffSupplyRefillOne(string arg)
        {
            string[] ps = (arg ?? "").Trim().Split('|');
            int mdId;
            if (ps.Length < 1 || !int.TryParse(ps[0].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out mdId) || mdId == 0)
                return "ERR args";
            // 复核 FO-02/MD-01：停用/未应用状态下任何补满（包括 allowSpawn=1）都必须被拒绝；
            // 显式 allowSpawn=1 必须在 UI 确认后携带，helper 只负责执行。
            if (!s_effSupplyEnabled) return "ERR disabled";
            bool allowSpawn = (ps.Length >= 2 && ps[1].Trim() == "1") || (s_effMagicMode == 2);

            if (s_fCompBuildingCompletes == null || s_mGoGetComponents == null || s_tManualDelivery == null || s_mUnityGetInstId == null)
                return "ERR no-api";
            IList blds = GetComponentItems(s_fCompBuildingCompletes);
            if (blds == null) return "ERR no-buildings";

            object targetMd = null;
            for (int i = 0; i < blds.Count && targetMd == null; i++)
            {
                object b = blds[i];
                if (!IsUnityAlive(b)) continue;
                try
                {
                    object go = s_pCompGameObject != null ? s_pCompGameObject.GetValue(b, null) : null;
                    if (!IsUnityAlive(go)) continue;
                    Array mds = s_mGoGetComponents.Invoke(go, new object[] { s_tManualDelivery }) as Array;
                    if (mds == null) continue;
                    for (int m = 0; m < mds.Length; m++)
                    {
                        object md = mds.GetValue(m);
                        if (!IsUnityAlive(md)) continue;
                        if ((int)s_mUnityGetInstId.Invoke(md, null) == mdId)
                        {
                            targetMd = md;
                            break;
                        }
                    }
                }
                catch { }
            }
            if (!IsUnityAlive(targetMd)) return "ERR not-found";

            object mdStorage = s_fMdStorage != null ? s_fMdStorage.GetValue(targetMd) : null;
            object reqTag = s_fMdReqTag != null ? s_fMdReqTag.GetValue(targetMd) : null;
            float cap = s_fMdCapacity != null ? Convert.ToSingle(s_fMdCapacity.GetValue(targetMd), CultureInfo.InvariantCulture) : 0f;
            if (!IsUnityAlive(mdStorage) || reqTag == null || cap <= 0f) return "ERR invalid-target";

            List<object> pickups = null;
            IList rawP = GetComponentItems(s_fCompPickupables);
            if (rawP != null)
            {
                pickups = new List<object>(rawP.Count);
                for (int i = 0; i < rawP.Count; i++)
                    if (rawP[i] != null) pickups.Add(rawP[i]);
            }
            byte[] worldIdx = s_fGridWorldIdx != null ? (s_fGridWorldIdx.GetValue(null) as byte[]) : null;
            int gridW = 0, gridC = 0;
            ReadGridDims(out gridW, out gridC);

            string how;
            float added = MagicRefillMachine(targetMd, mdStorage, reqTag, cap, allowSpawn, pickups, worldIdx, gridW, gridC, out how);
            if (added > 0.05f)
            {
                s_effStatMagicRefills++;
                string pid = ReadPrefabName(targetMd);
                string bName = ReadBuildingDisplayName(targetMd, pid);
                string matName = GetTagDisplayName(reqTag);
                int cell = ReadObjCell(mdStorage, gridW, gridC);
                int cx = (gridW > 0 && cell >= 0) ? (cell % gridW) : -1;
                int cy = (gridW > 0 && cell >= 0) ? (cell / gridW) : -1;
                AppendRingEvent(s_effEvents, string.Format(CultureInfo.InvariantCulture,
                    "{0}|{1}|{2}|{3},{4}|补入 {5} +{6:0.#} kg",
                    System.DateTime.Now.ToString("HH:mm:ss", CultureInfo.InvariantCulture),
                    how, bName, cx, cy, matName, added));
                return string.Format(CultureInfo.InvariantCulture, "OK added:{0:0.#}|how:{1}", added, how);
            }
            return allowSpawn ? "ERR already-full-or-unsupported" : "ERR no-stock";
        }

        static void RefreshRadarSnapshotOnly()
        {
            s_effRadar.Clear();
            if (s_fCompBuildingCompletes == null || s_mGoGetComponents == null || s_tManualDelivery == null
                || s_fMdCapacity == null || s_mUnityGetInstId == null)
                return;
            IList blds = GetComponentItems(s_fCompBuildingCompletes);
            if (blds == null) return;
            int gridW = 0, gridC = 0;
            ReadGridDims(out gridW, out gridC);
            HashSet<int> boostedStorageIds = new HashSet<int>();
            foreach (SavedPriorityModState pst in s_effPriorityStates.Values)
            {
                if (pst != null && pst.CurrentlyBoosted && pst.Chore != null && s_mFetchGetDest != null)
                {
                    try
                    {
                        object d = s_mFetchGetDest.Invoke(pst.Chore, null);
                        if (IsUnityAlive(d)) boostedStorageIds.Add((int)s_mUnityGetInstId.Invoke(d, null));
                    }
                    catch { }
                }
            }
            for (int i = 0; i < blds.Count; i++)
            {
                object b = blds[i];
                if (!IsUnityAlive(b)) continue;
                string pid = ReadPrefabName(b);
                try
                {
                    object go = s_pCompGameObject != null ? s_pCompGameObject.GetValue(b, null) : null;
                    if (!IsUnityAlive(go)) continue;
                    Array mds = s_mGoGetComponents.Invoke(go, new object[] { s_tManualDelivery }) as Array;
                    if (mds == null) continue;
                    for (int m = 0; m < mds.Length; m++)
                    {
                        object md = mds.GetValue(m);
                        if (!IsUnityAlive(md)) continue;
                        float cap = Convert.ToSingle(s_fMdCapacity.GetValue(md), CultureInfo.InvariantCulture);
                        if (cap <= 0f) continue;
                        bool paused = IsDeliveryPaused(md);
                        object mdStorage = s_fMdStorage != null ? s_fMdStorage.GetValue(md) : null;
                        int stId = IsUnityAlive(mdStorage) ? (int)s_mUnityGetInstId.Invoke(mdStorage, null) : 0;
                        float stored = 0f;
                        if (s_mMdMassStored != null)
                        {
                            try { stored = Convert.ToSingle(s_mMdMassStored.Invoke(md, null), CultureInfo.InvariantCulture); } catch { }
                        }
                        if (stored < 0f) stored = 0f;
                        int pct = (int)Math.Round(Math.Max(0f, Math.Min(100f, (stored / cap) * 100f)));
                        object reqTag = s_fMdReqTag != null ? s_fMdReqTag.GetValue(md) : null;
                        int cell = ReadObjCell(IsUnityAlive(mdStorage) ? mdStorage : b, gridW, gridC);
                        int cx = (gridW > 0 && cell >= 0) ? (cell % gridW) : -1;
                        int cy = (gridW > 0 && cell >= 0) ? (cell / gridW) : -1;
                        string status;
                        if (paused) status = "已暂停";
                        else if (s_effExcluded.Contains(pid)) status = "已排除";
                        else if (stId != 0 && boostedStorageIds.Contains(stId)) status = "已提权" + s_effUrgentPri + "级";
                        else if (pct <= 15) status = "急缺料";
                        else if (pct <= 35) status = "偏低";
                        else status = "正常";
                        s_effRadar.Add(new RadarSnapshotRow
                        {
                            PrefabId = SanitizeProtoToken(pid),
                            DisplayName = ReadBuildingDisplayName(b, pid),
                            MaterialName = GetTagDisplayName(reqTag),
                            StoredKg = stored,
                            CapacityKg = cap,
                            Pct = pct,
                            CellX = cx,
                            CellY = cy,
                            StatusText = status,
                            MdInstId = (int)s_mUnityGetInstId.Invoke(md, null),
                            Paused = paused
                        });
                    }
                }
                catch { }
            }
            s_effRadar.Sort((a, b) =>
            {
                if (a.Paused != b.Paused) return a.Paused ? 1 : -1;
                int c = a.Pct.CompareTo(b.Pct);
                if (c != 0) return c;
                return string.Compare(a.DisplayName, b.DisplayName, StringComparison.OrdinalIgnoreCase);
            });
        }

        static void TickEfficientSupply()
        {
            if (!s_effSupplyEnabled) return;

            IList blds = s_fCompBuildingCompletes != null ? GetComponentItems(s_fCompBuildingCompletes) : null;
            int gridW = 0, gridC = 0;
            ReadGridDims(out gridW, out gridC);
            byte[] worldIdx = s_fGridWorldIdx != null ? (s_fGridWorldIdx.GetValue(null) as byte[]) : null;
            int nowTick = Environment.TickCount;

            // A) Tune ManualDeliveryKG capacities, refillMass, MinimumMass & FillToCapacity (grouped by Storage)
            int tunedCount = 0;
            Dictionary<int, float> ratioByStorageId = new Dictionary<int, float>();
            Dictionary<int, string> prefabByStorageId = new Dictionary<int, string>();
            Dictionary<int, float> storageExtraDelta = new Dictionary<int, float>();
            List<object[]> magicCandidates = null;
            HashSet<int> aliveIds = new HashSet<int>();
            HashSet<int> aliveStorageIds = new HashSet<int>();

            if (blds != null && s_mGoGetComponents != null && s_tManualDelivery != null
                && s_fMdCapacity != null && s_fMdRefillMass != null && s_mUnityGetInstId != null)
            {
                for (int i = 0; i < blds.Count; i++)
                {
                    object b = blds[i];
                    if (!IsUnityAlive(b)) continue;
                    string pid = ReadPrefabName(b);
                    try
                    {
                        object go = s_pCompGameObject != null ? s_pCompGameObject.GetValue(b, null) : null;
                        if (!IsUnityAlive(go)) continue;
                        Array mds = s_mGoGetComponents.Invoke(go, new object[] { s_tManualDelivery }) as Array;
                        if (mds == null) continue;
                        for (int m = 0; m < mds.Length; m++)
                        {
                            object md = mds.GetValue(m);
                            if (!IsUnityAlive(md)) continue;
                            int cid = (int)s_mUnityGetInstId.Invoke(md, null);
                            aliveIds.Add(cid);

                            object mdStorage = s_fMdStorage != null ? s_fMdStorage.GetValue(md) : null;
                            int stId = IsUnityAlive(mdStorage) ? (int)s_mUnityGetInstId.Invoke(mdStorage, null) : 0;
                            if (stId != 0)
                            {
                                aliveStorageIds.Add(stId);
                                if (!prefabByStorageId.ContainsKey(stId)) prefabByStorageId[stId] = pid;
                            }

                            SavedDeliveryState st;
                            if (!s_origDeliveryParams.TryGetValue(cid, out st))
                            {
                                bool roundInt = s_fMdRoundInt != null && (bool)s_fMdRoundInt.GetValue(md);
                                float origCap = Convert.ToSingle(s_fMdCapacity.GetValue(md), CultureInfo.InvariantCulture);
                                st = new SavedDeliveryState
                                {
                                    Component = md,
                                    PrefabId = pid,
                                    StorageId = stId,
                                    OrigCapacity = origCap,
                                    OrigRefill = Convert.ToSingle(s_fMdRefillMass.GetValue(md), CultureInfo.InvariantCulture),
                                    OrigMinMass = s_fMdMinMass != null ? Convert.ToSingle(s_fMdMinMass.GetValue(md), CultureInfo.InvariantCulture) : 0f,
                                    OrigFillToCap = s_fMdFillToCap != null && (bool)s_fMdFillToCap.GetValue(md),
                                    UnitMode = (roundInt || origCap <= 5f)
                                };
                                s_origDeliveryParams[cid] = st;
                            }

                            if (st.OrigCapacity <= 0f) continue;

                            if (s_effExcluded.Contains(pid))
                            {
                                RestoreSingleDeliveryParam(st);
                                float curCapEx = st.OrigCapacity;
                                float storedEx = 0f;
                                if (IsUnityAlive(mdStorage) && s_mMdMassStored != null)
                                {
                                    try { storedEx = Convert.ToSingle(s_mMdMassStored.Invoke(md, null), CultureInfo.InvariantCulture); } catch { }
                                    float rEx = Math.Max(0f, Math.Min(1f, storedEx / curCapEx));
                                    float prevEx;
                                    if (!ratioByStorageId.TryGetValue(stId, out prevEx) || rEx < prevEx)
                                        ratioByStorageId[stId] = rEx;
                                }
                                continue;
                            }

                            float newCap = st.UnitMode ? st.OrigCapacity : (st.OrigCapacity * s_effCapMult);
                            if (!st.UnitMode)
                            {
                                s_fMdCapacity.SetValue(md, newCap);
                                if (stId != 0 && s_fStorageCapKg != null && IsUnityAlive(mdStorage))
                                {
                                    SavedStorageCapState sst;
                                    if (!s_origStorageCaps.TryGetValue(stId, out sst))
                                    {
                                        sst = new SavedStorageCapState
                                        {
                                            Component = mdStorage,
                                            OrigCapKg = Convert.ToSingle(s_fStorageCapKg.GetValue(mdStorage), CultureInfo.InvariantCulture)
                                        };
                                        s_origStorageCaps[stId] = sst;
                                    }
                                    float delta = Math.Max(0f, newCap - st.OrigCapacity);
                                    float accDelta;
                                    storageExtraDelta.TryGetValue(stId, out accDelta);
                                    storageExtraDelta[stId] = accDelta + delta;
                                }

                                float targetRefill = Math.Max(0.1f, newCap * (s_effRefillPct / 100f));
                                float capScaledOrigRefill = st.OrigRefill * s_effCapMult;
                                float newRefill = Math.Min(capScaledOrigRefill, targetRefill);
                                newRefill = Math.Max(0.1f, Math.Min(Math.Max(0.1f, newCap - 0.5f), newRefill));
                                s_fMdRefillMass.SetValue(md, newRefill);

                                if (s_fMdMinMass != null)
                                {
                                    float safeCeiling = Math.Max(0f, newCap - newRefill - 0.5f);
                                    float newMin = Math.Min(st.OrigMinMass, safeCeiling);
                                    s_fMdMinMass.SetValue(md, newMin);
                                }
                                if (s_fMdFillToCap != null)
                                    s_fMdFillToCap.SetValue(md, s_effFillFull ? true : st.OrigFillToCap);
                                tunedCount++;
                            }

                            float stored = 0f;
                            if (IsUnityAlive(mdStorage) && s_mMdMassStored != null)
                            {
                                try { stored = Convert.ToSingle(s_mMdMassStored.Invoke(md, null), CultureInfo.InvariantCulture); } catch { }
                                float ratio = Math.Max(0f, Math.Min(1f, stored / newCap));
                                float prev;
                                if (!ratioByStorageId.TryGetValue(stId, out prev) || ratio < prev)
                                    ratioByStorageId[stId] = ratio;

                                if (s_effMagicMode > 0 && !st.UnitMode && !IsDeliveryPaused(md))
                                {
                                    float trigRatio = Math.Max(0.15f, Math.Min(0.85f, s_effRefillPct / 100f));
                                    if (ratio <= trigRatio)
                                    {
                                        int lastMagicTick;
                                        if (!s_effMagicCooldownTick.TryGetValue(cid, out lastMagicTick)
                                            || unchecked((uint)(nowTick - lastMagicTick)) >= 1500u)
                                        {
                                            if (magicCandidates == null) magicCandidates = new List<object[]>(8);
                                            if (magicCandidates.Count < 8)
                                                magicCandidates.Add(new object[] { md, mdStorage, st.PrefabId, cid, newCap, ratio });
                                        }
                                    }
                                }
                            }
                        }
                    }
                    catch { }
                }
            }

            // Apply consolidated Storage.capacityKg adjustments once per storage
            foreach (KeyValuePair<int, SavedStorageCapState> kv in s_origStorageCaps)
            {
                if (!aliveStorageIds.Contains(kv.Key)) continue;
                float extra;
                storageExtraDelta.TryGetValue(kv.Key, out extra);
                if (IsUnityAlive(kv.Value.Component) && s_fStorageCapKg != null)
                {
                    try { s_fStorageCapKg.SetValue(kv.Value.Component, kv.Value.OrigCapKg + extra); } catch { }
                }
            }

            List<int> deadCid = new List<int>();
            foreach (int cid in s_origDeliveryParams.Keys)
                if (!aliveIds.Contains(cid)) deadCid.Add(cid);
            for (int i = 0; i < deadCid.Count; i++) s_origDeliveryParams.Remove(deadCid[i]);
            List<int> deadSt = new List<int>();
            foreach (int sid in s_origStorageCaps.Keys)
                if (!aliveStorageIds.Contains(sid)) deadSt.Add(sid);
            for (int i = 0; i < deadSt.Count; i++) s_origStorageCaps.Remove(deadSt[i]);
            s_effStatTunedMachines = tunedCount;

            // B) Carry weight bonus for live Duplicants (CarryAmount)
            ApplyCarryBonusToDupes(s_effCarryBonusKg);

            // C) Auto-Sweeper (SolidTransferArm) range / carry weight / turn rate boosts
            ApplyArmBoosts(blds);

            // D) Optional Magic Refill (teleport real stock, or spawn element when magicMode == 2)
            if (magicCandidates != null && magicCandidates.Count > 0)
            {
                List<object> pickupSnap = null;
                IList rawP = GetComponentItems(s_fCompPickupables);
                if (rawP != null)
                {
                    pickupSnap = new List<object>(rawP.Count);
                    for (int i = 0; i < rawP.Count; i++)
                        if (rawP[i] != null) pickupSnap.Add(rawP[i]);
                }
                for (int i = 0; i < magicCandidates.Count; i++)
                {
                    object[] item = magicCandidates[i];
                    object md = item[0];
                    object mdStorage = item[1];
                    string pid = item[2] as string ?? "";
                    int cid = (int)item[3];
                    float newCap = (float)item[4];
                    object reqTag = s_fMdReqTag != null ? s_fMdReqTag.GetValue(md) : null;
                    if (reqTag == null) continue;
                    string how;
                    float added = MagicRefillMachine(md, mdStorage, reqTag, newCap, s_effMagicMode == 2, pickupSnap, worldIdx, gridW, gridC, out how);
                    s_effMagicCooldownTick[cid] = nowTick;
                    if (added > 0.05f)
                    {
                        s_effStatMagicRefills++;
                        int cell = ReadObjCell(mdStorage, gridW, gridC);
                        int cx = (gridW > 0 && cell >= 0) ? (cell % gridW) : -1;
                        int cy = (gridW > 0 && cell >= 0) ? (cell / gridW) : -1;
                        AppendRingEvent(s_effEvents, string.Format(CultureInfo.InvariantCulture,
                            "{0}|{1}|{2}|{3},{4}|自动补入 {5} +{6:0.#} kg",
                            System.DateTime.Now.ToString("HH:mm:ss", CultureInfo.InvariantCulture),
                            how, ReadBuildingDisplayName(mdStorage, pid), cx, cy, GetTagDisplayName(reqTag), added));
                        int stIdUp = s_mUnityGetInstId != null ? (int)s_mUnityGetInstId.Invoke(mdStorage, null) : 0;
                        if (stIdUp != 0 && s_mMdMassStored != null)
                        {
                            try
                            {
                                float curAfter = Convert.ToSingle(s_mMdMassStored.Invoke(md, null), CultureInfo.InvariantCulture);
                                ratioByStorageId[stIdUp] = Math.Max(0f, Math.Min(1f, curAfter / newCap));
                            }
                            catch { }
                        }
                    }
                }
            }

            // E) Real urgent masterPriority boost (7..9) with fixed 12% exit buffer + idle duplicate chore merging
            List<object> chores = SnapshotActiveFetchChores();
            HashSet<int> aliveChoreIds = new HashSet<int>();
            Dictionary<string, List<object>> idleGroups = new Dictionary<string, List<object>>(StringComparer.Ordinal);
            float enterRatio = Math.Max(5, Math.Min(50, s_effUrgentPct)) / 100f;
            float exitRatio = Math.Min(0.95f, (Math.Max(5, Math.Min(50, s_effUrgentPct)) + 12) / 100f);

            for (int i = 0; i < chores.Count; i++)
            {
                object chore = chores[i];
                if (chore == null) continue;
                int choreId = 0;
                try { if (s_mChoreGetId != null) choreId = (int)s_mChoreGetId.Invoke(chore, null); } catch { }
                if (choreId != 0) aliveChoreIds.Add(choreId);

                object dest = null;
                try { if (s_mFetchGetDest != null) dest = s_mFetchGetDest.Invoke(chore, null); } catch { }
                if (!IsUnityAlive(dest)) continue;
                string pid = ReadPrefabName(dest);
                if (string.IsNullOrEmpty(pid) || s_effExcluded.Contains(pid))
                {
                    SavedPriorityModState exPst;
                    if (choreId != 0 && s_effPriorityStates.TryGetValue(choreId, out exPst))
                        RestoreSingleChorePriority(exPst);
                    continue;
                }

                string choreTypeId = "";
                try
                {
                    object ct = s_mChoreGetType != null ? s_mChoreGetType.Invoke(chore, null) : null;
                    if (ct != null && s_fResId != null) choreTypeId = s_fResId.GetValue(ct) as string ?? "";
                }
                catch { }
                if (s_effIgnoredUrgentChoreTypes.Contains(choreTypeId))
                {
                    SavedPriorityModState igPst;
                    if (choreId != 0 && s_effPriorityStates.TryGetValue(choreId, out igPst))
                        RestoreSingleChorePriority(igPst);
                    continue;
                }
                if (s_tConstructable != null && IsUnityAlive(GetUnityComponent(dest, s_tConstructable)))
                {
                    SavedPriorityModState ctPst;
                    if (choreId != 0 && s_effPriorityStates.TryGetValue(choreId, out ctPst))
                        RestoreSingleChorePriority(ctPst);
                    continue;
                }

                int stId = 0;
                try { if (s_mUnityGetInstId != null) stId = (int)s_mUnityGetInstId.Invoke(dest, null); } catch { }

                float ratio = 1f;
                bool hasRatio = stId != 0 && ratioByStorageId.TryGetValue(stId, out ratio);
                if (!hasRatio && s_mStorageCap != null && s_mStorageMass != null)
                {
                    try
                    {
                        float cap = Convert.ToSingle(s_mStorageCap.Invoke(dest, null), CultureInfo.InvariantCulture);
                        if (cap > 0f)
                        {
                            float stored = Convert.ToSingle(s_mStorageMass.Invoke(dest, null), CultureInfo.InvariantCulture);
                            ratio = Math.Max(0f, Math.Min(1f, stored / cap));
                            hasRatio = true;
                        }
                    }
                    catch { }
                }

                if (hasRatio && choreId != 0)
                {
                    bool allowedCritical = !s_effUrgentCriticalOnly
                        || s_effCriticalChoreTypes.Contains(choreTypeId)
                        || s_effCriticalPrefabs.Contains(pid);

                    SavedPriorityModState pst;
                    if (!s_effPriorityStates.TryGetValue(choreId, out pst))
                    {
                        object origMp = null;
                        int origMod = 0;
                        try
                        {
                            if (s_fChoreMasterPri != null) origMp = s_fChoreMasterPri.GetValue(chore);
                            if (s_mChoreGetPriMod != null) origMod = (int)s_mChoreGetPriMod.Invoke(chore, null);
                        }
                        catch { }
                        pst = new SavedPriorityModState
                        {
                            Chore = chore,
                            OrigPriorityMod = origMod,
                            OrigMasterPriority = origMp,
                            BoostedPriLevel = 0,
                            CurrentlyBoosted = false
                        };
                        s_effPriorityStates[choreId] = pst;
                    }

                    bool wantBoost = s_effUrgentBoost && allowedCritical
                        && (pst.CurrentlyBoosted ? (ratio < exitRatio) : (ratio <= enterRatio));

                    if (wantBoost)
                    {
                        try
                        {
                            bool isBasicLower = false;
                            if (pst.OrigMasterPriority != null && s_fPriClass != null && s_fPriValue != null && s_basicPriorityEnumVal != null && s_cPriSetting != null)
                            {
                                object origClass = s_fPriClass.GetValue(pst.OrigMasterPriority);
                                int origVal = Convert.ToInt32(s_fPriValue.GetValue(pst.OrigMasterPriority), CultureInfo.InvariantCulture);
                                if (origClass != null && origClass.Equals(s_basicPriorityEnumVal) && origVal < s_effUrgentPri)
                                    isBasicLower = true;
                            }
                            if (!pst.CurrentlyBoosted || pst.BoostedPriLevel != s_effUrgentPri)
                            {
                                bool firstTrigger = !pst.CurrentlyBoosted;
                                pst.CurrentlyBoosted = true;
                                pst.BoostedPriLevel = s_effUrgentPri;
                                if (isBasicLower && s_fChoreMasterPri != null && s_cPriSetting != null)
                                {
                                    object boostedMp = s_cPriSetting.Invoke(new object[] { s_basicPriorityEnumVal, s_effUrgentPri });
                                    s_fChoreMasterPri.SetValue(chore, boostedMp);
                                }
                                if (s_mChoreSetPriMod != null)
                                    s_mChoreSetPriMod.Invoke(chore, new object[] { pst.OrigPriorityMod + 30 });
                                if (firstTrigger)
                                {
                                    int cell = ReadObjCell(dest, gridW, gridC);
                                    int cx = (gridW > 0 && cell >= 0) ? (cell % gridW) : -1;
                                    int cy = (gridW > 0 && cell >= 0) ? (cell / gridW) : -1;
                                    AppendRingEvent(s_effEvents, string.Format(CultureInfo.InvariantCulture,
                                        "{0}|急救插队|{1}|{2},{3}|余量 {4:0}% 升至 {5} 级优先",
                                        System.DateTime.Now.ToString("HH:mm:ss", CultureInfo.InvariantCulture),
                                        ReadBuildingDisplayName(dest, pid), cx, cy, ratio * 100f, s_effUrgentPri));
                                }
                            }
                        }
                        catch { }
                    }
                    else if (pst.CurrentlyBoosted)
                    {
                        RestoreSingleChorePriority(pst);
                    }
                }

                if (s_effMergeDup && stId != 0 && s_mChoreGetDriver != null)
                {
                    object drv = null;
                    try { drv = s_mChoreGetDriver.Invoke(chore, null); } catch { }
                    if (!IsUnityAlive(drv))
                    {
                        int th = 0;
                        try { if (s_fFetchTagsHash != null) th = (int)s_fFetchTagsHash.GetValue(chore); } catch { }
                        string gk = stId.ToString(CultureInfo.InvariantCulture) + "|" + th.ToString(CultureInfo.InvariantCulture) + "|" + choreTypeId;
                        List<object> grp;
                        if (!idleGroups.TryGetValue(gk, out grp))
                        {
                            grp = new List<object>();
                            idleGroups[gk] = grp;
                        }
                        grp.Add(chore);
                    }
                }
            }

            List<int> deadChores = new List<int>();
            foreach (int cid in s_effPriorityStates.Keys)
                if (!aliveChoreIds.Contains(cid)) deadChores.Add(cid);
            for (int i = 0; i < deadChores.Count; i++) s_effPriorityStates.Remove(deadChores[i]);

            int boostedCount = 0;
            foreach (SavedPriorityModState pst in s_effPriorityStates.Values)
                if (pst.CurrentlyBoosted) boostedCount++;
            s_effStatBoostedChores = boostedCount;

            if (s_effMergeDup && s_mChoreCancel != null)
            {
                foreach (KeyValuePair<string, List<object>> kv in idleGroups)
                {
                    if (kv.Value.Count < 2) continue;
                    int bar = kv.Key.IndexOf('|');
                    int stId = 0;
                    if (bar > 0) int.TryParse(kv.Key.Substring(0, bar), NumberStyles.Integer, CultureInfo.InvariantCulture, out stId);
                    int lastTick;
                    if (stId != 0 && s_effMergeCooldownTick.TryGetValue(stId, out lastTick)
                        && unchecked((uint)(nowTick - lastTick)) < 5000u)
                        continue;

                    int keepIdx = 0;
                    float bestAmt = -1f;
                    for (int k = 0; k < kv.Value.Count; k++)
                    {
                        float amt = 0f;
                        try { if (s_mFetchGetAmt != null) amt = Convert.ToSingle(s_mFetchGetAmt.Invoke(kv.Value[k], null), CultureInfo.InvariantCulture); } catch { }
                        if (amt > bestAmt) { bestAmt = amt; keepIdx = k; }
                    }
                    int canceledNow = 0;
                    string bName = "";
                    for (int k = 0; k < kv.Value.Count; k++)
                    {
                        if (k == keepIdx) continue;
                        object dupChore = kv.Value[k];
                        try
                        {
                            if (bName.Length == 0 && s_mFetchGetDest != null)
                            {
                                object dest = s_mFetchGetDest.Invoke(dupChore, null);
                                bName = ReadBuildingDisplayName(dest, ReadPrefabName(dest));
                            }
                            s_mChoreCancel.Invoke(dupChore, new object[] { "TrainerEfficientSupplyMerge" });
                            canceledNow++;
                            s_effStatMergedTotal++;
                        }
                        catch { }
                    }
                    if (canceledNow > 0)
                    {
                        if (stId != 0) s_effMergeCooldownTick[stId] = nowTick;
                        AppendRingEvent(s_effEvents, string.Format(CultureInfo.InvariantCulture,
                            "{0}|合并重复搬运|{1}|-|取消 {2} 条重复空单，保留最大量",
                            System.DateTime.Now.ToString("HH:mm:ss", CultureInfo.InvariantCulture),
                            string.IsNullOrEmpty(bName) ? "设备" : bName,
                            canceledNow));
                    }
                }
            }

            // Refresh radar cache at end of tick
            RefreshRadarSnapshotOnly();
        }

        static void RestoreEfficientSupply()
        {
            foreach (SavedDeliveryState st in s_origDeliveryParams.Values)
                RestoreSingleDeliveryParam(st);
            s_origDeliveryParams.Clear();

            foreach (SavedStorageCapState sst in s_origStorageCaps.Values)
                RestoreSingleStorageCap(sst);
            s_origStorageCaps.Clear();

            foreach (SavedArmState ast in s_origArmParams.Values)
                RestoreSingleArm(ast);
            s_origArmParams.Clear();

            foreach (SavedPriorityModState pst in s_effPriorityStates.Values)
                RestoreSingleChorePriority(pst);
            s_effPriorityStates.Clear();

            ApplyCarryBonusToDupes(0);

            s_effMergeCooldownTick.Clear();
            s_effMagicCooldownTick.Clear();
            s_effStatTunedMachines = 0;
            s_effStatBoostedChores = 0;
            s_effStatBoostedArms = 0;
            s_effStatCarryDupes = 0;
        }

        static string CmdEffSupplyStatus()
        {
            RefreshRadarSnapshotOnly();
            StringBuilder sb = new StringBuilder();
            sb.AppendFormat(CultureInfo.InvariantCulture,
                "{0}|radar:{1}|logs:{2}",
                FormatEffHeader(),
                Math.Min(40, s_effRadar.Count),
                Math.Min(40, s_effEvents.Count));
            int rn = Math.Min(40, s_effRadar.Count);
            for (int i = 0; i < rn; i++)
            {
                RadarSnapshotRow r = s_effRadar[i];
                sb.Append('\n')
                    .Append("R|")
                    .Append(r.PrefabId).Append('|')
                    .Append(r.DisplayName).Append('|')
                    .Append(r.MaterialName).Append('|')
                    .Append(r.StoredKg.ToString("0.#", CultureInfo.InvariantCulture)).Append('|')
                    .Append(r.CapacityKg.ToString("0.#", CultureInfo.InvariantCulture)).Append('|')
                    .Append(r.Pct.ToString(CultureInfo.InvariantCulture)).Append('|')
                    .Append(r.CellX.ToString(CultureInfo.InvariantCulture)).Append('|')
                    .Append(r.CellY.ToString(CultureInfo.InvariantCulture)).Append('|')
                    .Append(SanitizeProtoToken(r.StatusText)).Append('|')
                    .Append(r.MdInstId.ToString(CultureInfo.InvariantCulture));
            }
            int en = Math.Min(40, s_effEvents.Count);
            for (int i = 0; i < en; i++)
                sb.Append("\nE|").Append(s_effEvents[i]);
            return sb.ToString();
        }

        // ==================== M2-②：增强信息卡 + 只读覆盖层快照 ====================

        static Func<int, T> BuildGridIndexerGetter<T>(FieldInfo staticIndexerField)
        {
            if (staticIndexerField == null) return null;
            try
            {
                MethodInfo mGet = staticIndexerField.FieldType.GetMethod("get_Item", ALL, null, new Type[] { typeof(int) }, null);
                if (mGet == null) return null;
                DynamicMethod dm = new DynamicMethod(
                    "ONI_GridGet_" + staticIndexerField.Name,
                    typeof(T),
                    new Type[] { typeof(int) },
                    typeof(Entry).Module,
                    true);
                ILGenerator il = dm.GetILGenerator();
                if (staticIndexerField.FieldType.IsValueType)
                    il.Emit(OpCodes.Ldsflda, staticIndexerField);
                else
                    il.Emit(OpCodes.Ldsfld, staticIndexerField);
                il.Emit(OpCodes.Ldarg_0);
                il.Emit(staticIndexerField.FieldType.IsValueType ? OpCodes.Call : OpCodes.Callvirt, mGet);
                il.Emit(OpCodes.Ret);
                return (Func<int, T>)dm.CreateDelegate(typeof(Func<int, T>));
            }
            catch
            {
                return null;
            }
        }

        static void InitOverlayReflection()
        {
            try
            {
                if (s_tGrid != null)
                {
                    s_fGridHeight = s_tGrid.GetField("HeightInCells", ALL);
                    s_fGridVisible = s_tGrid.GetField("Visible", ALL);
                    s_fGridLightCount = s_tGrid.GetField("LightCount", ALL);
                    s_fGridRadiation = s_tGrid.GetField("Radiation", ALL);
                    s_fGridRevealed = s_tGrid.GetField("Revealed", ALL);
                    s_fnGridElemIdx = BuildGridIndexerGetter<ushort>(s_fGridElemIdx);
                    s_fnGridMass = BuildGridIndexerGetter<float>(s_fGridMass);
                    s_fnGridTemp = BuildGridIndexerGetter<float>(s_fGridTemp);
                    s_fnGridRad = BuildGridIndexerGetter<float>(s_fGridRadiation);
                    s_fnGridRev = BuildGridIndexerGetter<bool>(s_fGridRevealed);
                }
                if (s_tObjectLayer != null)
                {
                    try { s_layerPickupables = Enum.Parse(s_tObjectLayer, "Pickupables"); } catch { }
                    try { s_layerLogicWire = Enum.Parse(s_tObjectLayer, "LogicWire"); } catch { }
                    try { s_layerLogicGate = Enum.Parse(s_tObjectLayer, "LogicGate"); } catch { }
                }
                Type tWc = s_asmCs.GetType("WorldContainer", false);
                if (tWc != null) s_pWorldSize = tWc.GetProperty("WorldSize", ALL);

                Type tElem = s_asmCs.GetType("Element", false);
                if (tElem != null)
                {
                    s_fElemId = tElem.GetField("id", ALL);
                    s_fElemState = tElem.GetField("state", ALL);
                    s_fElemSub = tElem.GetField("substance", ALL);
                    s_mElemGetName = tElem.GetMethod("get_name", ALL, null, Type.EmptyTypes, null);
                }
                Type tSub = s_asmCs.GetType("Substance", false);
                if (tSub != null) s_fSubColour = tSub.GetField("colour", ALL);
                Type tC32 = s_asmCore.GetType("UnityEngine.Color32", false);
                if (tC32 != null)
                {
                    s_fColR = tC32.GetField("r", ALL);
                    s_fColG = tC32.GetField("g", ALL);
                    s_fColB = tC32.GetField("b", ALL);
                }

                if (s_tDb != null) s_fDbDiseases = s_tDb.GetField("Diseases", ALL);
                Type tDis = s_asmCs.GetType("Klei.AI.Disease", false);
                if (tDis != null) s_mDiseaseGetName = tDis.GetMethod("get_Name", ALL, null, Type.EmptyTypes, null);
                if (s_tStorage != null) s_fStorageItems = s_tStorage.GetField("items", ALL);

                s_tEnergyConsumer = s_asmCs.GetType("EnergyConsumer", false);
                if (s_tEnergyConsumer != null)
                {
                    s_mEcWattsNeeded = s_tEnergyConsumer.GetMethod("get_WattsNeededWhenActive", ALL, null, Type.EmptyTypes, null);
                    s_mEcWattsUsed = s_tEnergyConsumer.GetMethod("get_WattsUsed", ALL, null, Type.EmptyTypes, null);
                    s_mEcIsPowered = s_tEnergyConsumer.GetMethod("get_IsPowered", ALL, null, Type.EmptyTypes, null);
                }
                s_tGenerator = s_asmCs.GetType("Generator", false);
                if (s_tGenerator != null)
                {
                    s_mGenRating = s_tGenerator.GetMethod("get_WattageRating", ALL, null, Type.EmptyTypes, null);
                    s_mGenJoules = s_tGenerator.GetMethod("get_JoulesAvailable", ALL, null, Type.EmptyTypes, null);
                    s_mGenCap = s_tGenerator.GetMethod("get_Capacity", ALL, null, Type.EmptyTypes, null);
                }
                s_tBattery = s_asmCs.GetType("Battery", false);
                if (s_tBattery != null)
                {
                    s_mBatJoules = s_tBattery.GetMethod("get_JoulesAvailable", ALL, null, Type.EmptyTypes, null);
                    s_mBatCap = s_tBattery.GetMethod("get_Capacity", ALL, null, Type.EmptyTypes, null);
                    s_mBatPct = s_tBattery.GetMethod("get_PercentFull", ALL, null, Type.EmptyTypes, null);
                }

                if (s_tGame != null)
                {
                    s_fGameLogicSys = s_tGame.GetField("logicCircuitSystem", ALL);
                    s_fGameLogicMgr = s_tGame.GetField("logicCircuitManager", ALL);
                }
                Type tLcm = s_asmCs.GetType("LogicCircuitManager", false);
                if (tLcm != null)
                    s_mLcmGetNetForCell = tLcm.GetMethod("GetNetworkForCell", ALL, null, new Type[] { typeof(int) }, null);
                Type tUn = s_asmCs.GetType("UtilityNetwork", false);
                if (tUn != null) s_fNetId = tUn.GetField("id", ALL);

                Type tLcn = s_asmCs.GetType("LogicCircuitNetwork", false);
                if (tLcn != null)
                {
                    s_mLcnOutVal = tLcn.GetMethod("get_OutputValue", ALL, null, Type.EmptyTypes, null);
                    s_mLcnWireCount = tLcn.GetMethod("get_WireCount", ALL, null, Type.EmptyTypes, null);
                    s_mLcnSenders = tLcn.GetMethod("get_Senders", ALL, null, Type.EmptyTypes, null);
                    s_mLcnReceivers = tLcn.GetMethod("get_Receivers", ALL, null, Type.EmptyTypes, null);
                    s_mLcnBitsUsed = tLcn.GetMethod("GetBitsUsed", ALL, null, Type.EmptyTypes, null);
                    s_fLcnWireGroups = tLcn.GetField("wireGroups", ALL);
                    s_fLcnOverloadedWire = tLcn.GetField("targetOverloadedWire", ALL);
                }
                s_tLogicWire = s_asmCs.GetType("LogicWire", false);
                if (s_tLogicWire != null)
                {
                    s_mLwGetNetCell = s_tLogicWire.GetMethod("GetNetworkCell", ALL, null, Type.EmptyTypes, null);
                    s_fLwMaxBitDepth = s_tLogicWire.GetField("MaxBitDepth", ALL);
                }
                s_tILogicSender = s_asmCs.GetType("ILogicEventSender", false);
                if (s_tILogicSender != null)
                {
                    s_mSenderCell = s_tILogicSender.GetMethod("GetLogicCell", ALL, null, Type.EmptyTypes, null);
                    s_mSenderVal = s_tILogicSender.GetMethod("GetLogicValue", ALL, null, Type.EmptyTypes, null);
                }
                s_tILogicReceiver = s_asmCs.GetType("ILogicEventReceiver", false);
                if (s_tILogicReceiver != null)
                    s_mReceiverCell = s_tILogicReceiver.GetMethod("GetLogicCell", ALL, null, Type.EmptyTypes, null);

                // 房间（Room）只读绑定；任一环节缺失即降级为「无房间信息」，不影响其余字段
                try
                {
                    if (s_tGame != null) s_fGameRoomProber = s_tGame.GetField("roomProber", ALL);
                    Type tRp = s_asmCs.GetType("RoomProber", false);
                    if (tRp != null)
                    {
                        try { s_mRpGetCavityForCell = tRp.GetMethod("GetCavityForCell", ALL, null, new Type[] { typeof(int) }, null); }
                        catch { s_mRpGetCavityForCell = null; }
                        if (s_mRpGetCavityForCell == null)
                        {
                            try { s_mRpGetCavityForCell = tRp.GetMethod("GetCavityForCell", ALL); }
                            catch { s_mRpGetCavityForCell = null; }
                        }
                    }
                    Type tCav = s_asmCs.GetType("CavityInfo", false);
                    if (tCav != null)
                    {
                        s_fCavRoom = tCav.GetField("room", ALL);
                        s_pCavNumCells = tCav.GetProperty("NumCells", ALL);
                    }
                    Type tRoom = s_asmCs.GetType("Room", false);
                    if (tRoom != null)
                    {
                        try { s_mRoomGetProperName = tRoom.GetMethod("GetProperName", ALL, null, Type.EmptyTypes, null); }
                        catch { s_mRoomGetProperName = null; }
                    }
                }
                catch { }

                // 殖民地状态只读绑定（缺失时 COLONYINFO 返回 0，不影响其他命令）
                try
                {
                    s_tGameClock = s_asmCs.GetType("GameClock", false);
                    if (s_tGameClock != null)
                    {
                        s_fGameClockInstance = s_tGameClock.GetField("Instance", ALL);
                        try { s_mGameClockGetCycle = s_tGameClock.GetMethod("GetCycle", ALL, null, Type.EmptyTypes, null); }
                        catch { s_mGameClockGetCycle = null; }
                        try { s_mGameClockCyclePct = s_tGameClock.GetMethod("GetCurrentCycleAsPercentage", ALL, null, Type.EmptyTypes, null); }
                        catch { s_mGameClockCyclePct = null; }
                    }
                }
                catch { }
            }
            catch { }
        }

        static ushort FastElemIdx(int cell, object boxIdxer, object[] arg1)
        {
            if (s_fnGridElemIdx != null) return s_fnGridElemIdx(cell);
            arg1[0] = cell;
            return (ushort)s_mGridGetElemIdx.Invoke(boxIdxer, arg1);
        }

        static float FastMass(int cell, object boxMass, object[] arg1)
        {
            if (s_fnGridMass != null) return s_fnGridMass(cell);
            arg1[0] = cell;
            return (float)s_mGridGetMass.Invoke(boxMass, arg1);
        }

        static float FastTemp(int cell, object boxTemp, object[] arg1)
        {
            if (s_fnGridTemp != null) return s_fnGridTemp(cell);
            arg1[0] = cell;
            return (float)s_mGridGetTemp.Invoke(boxTemp, arg1);
        }

        static float FastRad(int cell)
        {
            if (s_fnGridRad != null)
            {
                try { return s_fnGridRad(cell); } catch { }
            }
            return 0f;
        }

        static bool FastRevealed(int cell)
        {
            if (s_fnGridRev != null)
            {
                try { return s_fnGridRev(cell); } catch { }
            }
            return true;
        }

        static object ReadGridObjectAt(int cell, object layerEnum)
        {
            if (layerEnum == null || s_fGridObjects == null || s_mObjectLayerGetItem == null) return null;
            try
            {
                object gridObjs = s_fGridObjects.GetValue(null);
                return gridObjs != null ? s_mObjectLayerGetItem.Invoke(gridObjs, new object[] { cell, (int)layerEnum }) : null;
            }
            catch { return null; }
        }

        static string SanitizeFieldToken(string s)
        {
            return SanitizeProtoToken(s).Replace('\t', ' ').Replace('^', ' ');
        }

        struct OverlayWorldBox
        {
            public int Id;
            public string Name;
            public int OffX, OffY, W, H;
        }

        static List<OverlayWorldBox> CollectOverlayWorlds()
        {
            List<OverlayWorldBox> worlds = new List<OverlayWorldBox>();
            int gridW = s_fGridW != null ? (int)s_fGridW.GetValue(null) : 0;
            int gridH = s_fGridHeight != null ? (int)s_fGridHeight.GetValue(null) : 0;
            if (s_fClusterMgrInst != null && s_pClusterWorldContainers != null)
            {
                try
                {
                    object cm = s_fClusterMgrInst.GetValue(null);
                    IList wcs = cm != null ? (s_pClusterWorldContainers.GetValue(cm, null) as IList) : null;
                    if (wcs != null)
                    {
                        for (int i = 0; i < wcs.Count; i++)
                        {
                            object wc = wcs[i];
                            if (!IsUnityAlive(wc) || s_fWorldId == null) continue;
                            int wid = (int)s_fWorldId.GetValue(wc);
                            int ox, oy;
                            string wname = GetWorldDisplayNameSafe(wid, out ox, out oy);
                            int ww = gridW, wh = gridH;
                            if (s_pWorldSize != null && s_fV2ix != null && s_fV2iy != null)
                            {
                                object ws = s_pWorldSize.GetValue(wc, null);
                                if (ws != null)
                                {
                                    ww = (int)s_fV2ix.GetValue(ws);
                                    wh = (int)s_fV2iy.GetValue(ws);
                                }
                            }
                            if (ww > 0 && wh > 0)
                            {
                                worlds.Add(new OverlayWorldBox { Id = wid, Name = SanitizeFieldToken(wname), OffX = ox, OffY = oy, W = ww, H = wh });
                            }
                        }
                    }
                }
                catch { }
            }
            if (worlds.Count == 0 && gridW > 0 && gridH > 0)
                worlds.Add(new OverlayWorldBox { Id = 0, Name = "主殖民地", OffX = 0, OffY = 0, W = gridW, H = gridH });
            return worlds;
        }

        static OverlayWorldBox PickOverlayWorld(int requestedWorldId, List<OverlayWorldBox> worlds)
        {
            int targetId = requestedWorldId;
            if (targetId < 0 && s_fClusterMgrInst != null && s_pClusterActiveWorldId != null)
            {
                try
                {
                    object cm = s_fClusterMgrInst.GetValue(null);
                    if (cm != null) targetId = (int)s_pClusterActiveWorldId.GetValue(cm, null);
                }
                catch { }
            }
            for (int i = 0; i < worlds.Count; i++)
                if (worlds[i].Id == targetId) return worlds[i];
            return worlds[0];
        }

        static void BuildElementLookup(
            out IList elems,
            out string[] ids,
            out string[] names,
            out byte[] states,
            out byte[] rgbR,
            out byte[] rgbG,
            out byte[] rgbB)
        {
            elems = s_fElements != null ? (s_fElements.GetValue(null) as IList) : null;
            int n = elems != null ? elems.Count : 0;
            ids = new string[n];
            names = new string[n];
            states = new byte[n];
            rgbR = new byte[n];
            rgbG = new byte[n];
            rgbB = new byte[n];
            for (int i = 0; i < n; i++)
            {
                object e = elems[i];
                if (e == null) { ids[i] = ""; names[i] = ""; continue; }
                try
                {
                    object eidObj = s_fElemId != null ? s_fElemId.GetValue(e) : null;
                    ids[i] = eidObj != null ? SanitizeFieldToken(eidObj.ToString()) : ("E" + i);
                    string nm = s_mElemGetName != null ? (s_mElemGetName.Invoke(e, null) as string) : ids[i];
                    names[i] = SanitizeFieldToken(string.IsNullOrEmpty(nm) ? ids[i] : nm);
                    object stObj = s_fElemState != null ? s_fElemState.GetValue(e) : null;
                    states[i] = stObj != null ? (byte)(Convert.ToInt32(stObj) & 3) : (byte)0;
                    object sub = s_fElemSub != null ? s_fElemSub.GetValue(e) : null;
                    object col = (sub != null && s_fSubColour != null) ? s_fSubColour.GetValue(sub) : null;
                    if (col != null && s_fColR != null && s_fColG != null && s_fColB != null)
                    {
                        rgbR[i] = Convert.ToByte(s_fColR.GetValue(col));
                        rgbG[i] = Convert.ToByte(s_fColG.GetValue(col));
                        rgbB[i] = Convert.ToByte(s_fColB.GetValue(col));
                    }
                    else
                    {
                        rgbR[i] = 128; rgbG[i] = 128; rgbB[i] = 128;
                    }
                }
                catch { ids[i] = ""; names[i] = ""; }
            }
        }

        static string ReadDiseaseName(byte dIdx)
        {
            if (dIdx == 255 || s_mDbGet == null || s_fDbDiseases == null || s_mDiseaseGetName == null) return "";
            try
            {
                object db = s_mDbGet.Invoke(null, null);
                object disSet = db != null ? s_fDbDiseases.GetValue(db) : null;
                FieldInfo fr = disSet != null ? FindFieldChain(disSet.GetType(), "resources") : null;
                IList res = fr != null ? (fr.GetValue(disSet) as IList) : null;
                if (res != null && dIdx < res.Count && res[dIdx] != null)
                {
                    string nm = s_mDiseaseGetName.Invoke(res[dIdx], null) as string;
                    return SanitizeFieldToken(nm);
                }
            }
            catch { }
            return "病菌#" + dIdx;
        }

        static void CommitTempFile(string tmpPath, string finalPath)
        {
            string dir = Path.GetDirectoryName(finalPath);
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir)) Directory.CreateDirectory(dir);
            if (File.Exists(finalPath)) File.Delete(finalPath);
            File.Move(tmpPath, finalPath);
        }

        static bool EnsureSpeedControlReflection()
        {
            if (s_scsReflInit) return s_tScs != null;
            if (s_asmCs == null)
            {
                try { InitInSaveReflection(); } catch { }
            }
            if (s_asmCs == null) return false;
            s_scsReflInit = true;
            try
            {
                s_tScs = s_asmCs.GetType("SpeedControlScreen", false);
                if (s_tScs == null) return false;
                s_mScsGetInst = s_tScs.GetMethod("get_Instance", ALL, null, Type.EmptyTypes, null);
                s_mScsGetPaused = s_tScs.GetMethod("get_IsPaused", ALL, null, Type.EmptyTypes, null);
                s_mScsGetSpeed = s_tScs.GetMethod("GetSpeed", ALL, null, Type.EmptyTypes, null);
                s_mScsSetSpeed = s_tScs.GetMethod("SetSpeed", ALL, null, new Type[] { typeof(int) }, null);
                s_mScsOnChanged = s_tScs.GetMethod("OnChanged", ALL, null, Type.EmptyTypes, null);
                s_mScsTogglePause = s_tScs.GetMethod("TogglePause", ALL, null, new Type[] { typeof(bool) }, null);
                s_mScsTogglePauseNoArg = s_tScs.GetMethod("TogglePause", ALL, null, Type.EmptyTypes, null);
                s_mScsPlaySound = s_tScs.GetMethod("PlaySpeedChangeSound", ALL, null, new Type[] { typeof(float) }, null);
                s_fScsNorm = s_tScs.GetField("normalSpeed", ALL);
                s_fScsFast = s_tScs.GetField("fastSpeed", ALL);
                s_fScsUltra = s_tScs.GetField("ultraSpeed", ALL);
                s_fScsSlowBtn = s_tScs.GetField("slowButton", ALL);
                s_fScsMedBtn = s_tScs.GetField("mediumButton", ALL);
                s_fScsFastBtn = s_tScs.GetField("fastButton", ALL);
                s_fScsSpeed = s_tScs.GetField("speed", ALL);
                s_fScsPauseCount = s_tScs.GetField("pauseCount", ALL);
                s_tPauseScreen = s_asmCs != null ? s_asmCs.GetType("PauseScreen", false) : null;
                Type tTime = ResolveUnityType("UnityEngine.Time");
                if (tTime != null) s_pTimeScale = tTime.GetProperty("timeScale", ALL);
                return true;
            }
            catch
            {
                s_tScs = null;
                return false;
            }
        }

        static object GetSpeedControlInstance()
        {
            if (!EnsureSpeedControlReflection() || s_mScsGetInst == null) return null;
            try
            {
                object inst = s_mScsGetInst.Invoke(null, null);
                return IsUnityAlive(inst) ? inst : null;
            }
            catch { return null; }
        }

        static float CustomSlotSpeed(int slot)
        {
            if (slot == 0) return s_customSlot0Speed;
            if (slot == 1) return s_customSlot1Speed;
            return s_customSlot2Speed;
        }

        static float ClampSlotSpeedValue(float val)
        {
            if (val <= 0.05f) return 0f;
            if (val < 1f) return 1f;
            if (val > 12f) return 12f;
            return val;
        }

        static int ReadScsPauseCount(object scsInst)
        {
            if (scsInst != null && s_fScsPauseCount != null)
            {
                try { return Convert.ToInt32(s_fScsPauseCount.GetValue(scsInst)); }
                catch { }
            }
            return ReadScsPaused(scsInst) ? 1 : 0;
        }

        static bool IsModalPauseActive(object scsInst)
        {
            if (ReadScsPauseCount(scsInst) >= 2) return true;
            if (s_tPauseScreen != null)
            {
                try
                {
                    object psInst = GetStaticSingleton(s_tPauseScreen);
                    if (IsUnityAlive(psInst))
                    {
                        PropertyInfo piGo = psInst.GetType().GetProperty("gameObject", ALL);
                        object go = piGo != null ? piGo.GetValue(psInst, null) : null;
                        if (IsUnityAlive(go))
                        {
                            PropertyInfo piActive = go.GetType().GetProperty("activeInHierarchy", ALL);
                            if (piActive != null)
                            {
                                object av = piActive.GetValue(go, null);
                                if (av is bool && (bool)av) return true;
                            }
                        }
                    }
                }
                catch { }
            }
            return false;
        }

        static float DefaultSlotSpeed(int slot)
        {
            if (s_customSlotsEnabled) return CustomSlotSpeed(slot);
            if (slot == 0) return s_origNormSpd > 0.05f ? s_origNormSpd : 1f;
            if (slot == 1) return s_origFastSpd > 0.05f ? s_origFastSpd : 2f;
            return s_origUltraSpd > 0.05f ? s_origUltraSpd : 3f;
        }

        static bool ReadScsPaused(object scsInst)
        {
            if (scsInst == null || s_mScsGetPaused == null) return false;
            try
            {
                object pv = s_mScsGetPaused.Invoke(scsInst, null);
                if (pv is bool) return (bool)pv;
            }
            catch { }
            return false;
        }

        static int ReadScsSlot(object scsInst)
        {
            if (scsInst == null) return 0;
            try
            {
                if (s_mScsGetSpeed != null)
                    return Convert.ToInt32(s_mScsGetSpeed.Invoke(scsInst, null));
            }
            catch { }
            try
            {
                if (s_fScsSpeed != null)
                    return Convert.ToInt32(s_fScsSpeed.GetValue(scsInst));
            }
            catch { }
            return 0;
        }

        static float ReadSlotFieldSpeed(object scsInst, int slot)
        {
            if (scsInst == null) return DefaultSlotSpeed(slot);
            try
            {
                FieldInfo f = slot == 0 ? s_fScsNorm : (slot == 1 ? s_fScsFast : s_fScsUltra);
                if (f != null)
                {
                    float v = Convert.ToSingle(f.GetValue(scsInst));
                    if (s_customSlotsEnabled)
                    {
                        if (v >= 0f) return v;
                    }
                    else
                    {
                        if (v > 0.01f) return v;
                    }
                }
            }
            catch { }
            return DefaultSlotSpeed(slot);
        }

        static void WriteSlotFieldSpeed(object scsInst, int slot, float val)
        {
            if (scsInst == null) return;
            try
            {
                FieldInfo f = slot == 0 ? s_fScsNorm : (slot == 1 ? s_fScsFast : s_fScsUltra);
                if (f != null) f.SetValue(scsInst, val);
            }
            catch { }
        }

        static float ReadUnityTimeScale()
        {
            try
            {
                if (s_pTimeScale == null)
                {
                    Type tTime = ResolveUnityType("UnityEngine.Time");
                    if (tTime != null) s_pTimeScale = tTime.GetProperty("timeScale", ALL);
                }
                if (s_pTimeScale != null)
                {
                    object v = s_pTimeScale.GetValue(null, null);
                    if (v != null) return Convert.ToSingle(v);
                }
            }
            catch { }
            return -1f;
        }

        static void WriteUnityTimeScale(float val)
        {
            try
            {
                if (s_pTimeScale == null)
                {
                    Type tTime = ResolveUnityType("UnityEngine.Time");
                    if (tTime != null) s_pTimeScale = tTime.GetProperty("timeScale", ALL);
                }
                if (s_pTimeScale != null)
                    s_pTimeScale.SetValue(null, val, null);
            }
            catch { }
        }

        static void RestoreTrainerSpeedOverride(object scsInst)
        {
            if (!s_trainerSpeedOverride) return;
            int prevSlot = s_trainerTargetSlot;
            float prevVal = s_savedSlotPrevVal;
            s_trainerSpeedOverride = false;
            s_trainerTargetSlot = -1;
            s_savedSlotPrevVal = -1f;
            if (scsInst != null && prevSlot >= 0)
            {
                float restore = prevVal > 0.05f ? prevVal : DefaultSlotSpeed(prevSlot);
                WriteSlotFieldSpeed(scsInst, prevSlot, restore);
            }
        }

        static void AttachScsToggleCallback(object btn, string staticMethodName)
        {
            if (!IsUnityAlive(btn)) return;
            try
            {
                MethodInfo mAdd = btn.GetType().GetMethod("add_onClick", ALL);
                if (mAdd == null) return;
                ParameterInfo[] ps = mAdd.GetParameters();
                if (ps.Length != 1) return;
                MethodInfo target = typeof(Entry).GetMethod(staticMethodName, ALL);
                if (target == null) return;
                Delegate del = Delegate.CreateDelegate(ps[0].ParameterType, null, target, false);
                if (del != null) mAdd.Invoke(btn, new object[] { del });
            }
            catch { }
        }

        static void OnScsBtn0() { OnTopLeftSpeedButtonClicked(0); }
        static void OnScsBtn1() { OnTopLeftSpeedButtonClicked(1); }
        static void OnScsBtn2() { OnTopLeftSpeedButtonClicked(2); }

        static void OnTopLeftSpeedButtonClicked(int slot)
        {
            if (s_suppressScsBtnHook) return;
            object inst = GetSpeedControlInstance();
            if (inst == null) return;
            bool hadOverride = s_trainerSpeedOverride;
            if (hadOverride)
                RestoreTrainerSpeedOverride(inst);
            s_lastKnownSpeedSlot = slot;
            if (hadOverride)
            {
                try { if (s_mScsOnChanged != null) s_mScsOnChanged.Invoke(inst, null); } catch { }
            }
        }

        static void EnsureSpeedControlHooked(object scsInst)
        {
            if (!IsUnityAlive(scsInst) || object.ReferenceEquals(scsInst, s_hookedScsInst)) return;
            s_hookedScsInst = scsInst;
            s_trainerSpeedOverride = false;
            s_trainerTargetSlot = -1;
            s_savedSlotPrevVal = -1f;
            s_trainerTargetSpeed = 1f;
            s_origNormSpd = 1f;
            s_origFastSpd = 2f;
            s_origUltraSpd = 3f;
            try
            {
                if (s_fScsNorm != null) { float v = Convert.ToSingle(s_fScsNorm.GetValue(scsInst)); if (v > 0.05f) s_origNormSpd = v; }
                if (s_fScsFast != null) { float v = Convert.ToSingle(s_fScsFast.GetValue(scsInst)); if (v > 0.05f) s_origFastSpd = v; }
                if (s_fScsUltra != null) { float v = Convert.ToSingle(s_fScsUltra.GetValue(scsInst)); if (v > 0.05f) s_origUltraSpd = v; }
            }
            catch { }
            if (s_customSlotsEnabled)
            {
                WriteSlotFieldSpeed(scsInst, 0, s_customSlot0Speed);
                WriteSlotFieldSpeed(scsInst, 1, s_customSlot1Speed);
                WriteSlotFieldSpeed(scsInst, 2, s_customSlot2Speed);
            }
            try
            {
                s_lastKnownSpeedSlot = ReadScsSlot(scsInst);
            }
            catch { s_lastKnownSpeedSlot = -1; }
            try
            {
                if (s_fScsSlowBtn != null) AttachScsToggleCallback(s_fScsSlowBtn.GetValue(scsInst), "OnScsBtn0");
                if (s_fScsMedBtn != null) AttachScsToggleCallback(s_fScsMedBtn.GetValue(scsInst), "OnScsBtn1");
                if (s_fScsFastBtn != null) AttachScsToggleCallback(s_fScsFastBtn.GetValue(scsInst), "OnScsBtn2");
            }
            catch { }
        }

        static void SyncSpeedControlFrame()
        {
            object inst = GetSpeedControlInstance();
            if (inst == null)
            {
                s_hookedScsInst = null;
                s_lastKnownSpeedSlot = -1;
                s_trainerSpeedOverride = false;
                s_trainerTargetSlot = -1;
                s_savedSlotPrevVal = -1f;
                return;
            }
            EnsureSpeedControlHooked(inst);
            try
            {
                int curSlot = ReadScsSlot(inst);
                if (s_lastKnownSpeedSlot >= 0 && curSlot != s_lastKnownSpeedSlot)
                {
                    if (s_trainerSpeedOverride)
                    {
                        RestoreTrainerSpeedOverride(inst);
                        if (s_mScsOnChanged != null) s_mScsOnChanged.Invoke(inst, null);
                    }
                    s_lastKnownSpeedSlot = curSlot;
                }
                else if (s_lastKnownSpeedSlot < 0)
                {
                    s_lastKnownSpeedSlot = curSlot;
                }
                if (s_customSlotsEnabled)
                {
                    for (int sl = 0; sl < 3; sl++)
                    {
                        if (s_trainerSpeedOverride && sl == s_trainerTargetSlot) continue;
                        float wantField = CustomSlotSpeed(sl);
                        if (Math.Abs(ReadSlotFieldSpeed(inst, sl) - wantField) > 0.05f)
                            WriteSlotFieldSpeed(inst, sl, wantField);
                    }
                    bool paused = ReadScsPaused(inst);
                    if (paused)
                    {
                        float ts = ReadUnityTimeScale();
                        if (s_customPauseSpeed > 0.05f && !IsModalPauseActive(inst))
                        {
                            if (Math.Abs(ts - s_customPauseSpeed) > 0.05f)
                                WriteUnityTimeScale(s_customPauseSpeed);
                        }
                        else if (ts > 0.01f)
                        {
                            WriteUnityTimeScale(0f);
                        }
                    }
                    else if (!s_trainerSpeedOverride)
                    {
                        float want = CustomSlotSpeed(curSlot);
                        float ts = ReadUnityTimeScale();
                        if (want <= 0.01f)
                        {
                            if (ts > 0.01f) WriteUnityTimeScale(0f);
                        }
                        else if (Math.Abs(ts - want) > 0.05f)
                        {
                            WriteUnityTimeScale(want);
                        }
                    }
                }
                else if (s_trainerSpeedOverride && curSlot == s_trainerTargetSlot)
                {
                    if (!ReadScsPaused(inst))
                    {
                        float fSpd = ReadSlotFieldSpeed(inst, curSlot);
                        float ts = ReadUnityTimeScale();
                        if (Math.Abs(fSpd - s_trainerTargetSpeed) > 0.05f)
                            WriteSlotFieldSpeed(inst, curSlot, s_trainerTargetSpeed);
                        if (ts > 0.01f && Math.Abs(ts - s_trainerTargetSpeed) > 0.05f)
                            WriteUnityTimeScale(s_trainerTargetSpeed);
                    }
                }
                if (s_customSlotsEnabled && s_trainerSpeedOverride && curSlot == s_trainerTargetSlot && !ReadScsPaused(inst))
                {
                    float fSpd = ReadSlotFieldSpeed(inst, curSlot);
                    float ts = ReadUnityTimeScale();
                    if (Math.Abs(fSpd - s_trainerTargetSpeed) > 0.05f)
                        WriteSlotFieldSpeed(inst, curSlot, s_trainerTargetSpeed);
                    if (ts > 0.01f && Math.Abs(ts - s_trainerTargetSpeed) > 0.05f)
                        WriteUnityTimeScale(s_trainerTargetSpeed);
                }
            }
            catch { }
        }

        static void ReadSpeedControlState(object scsInst, out bool paused, out int slot, out float activeSpd)
        {
            paused = false;
            slot = 0;
            activeSpd = 1f;
            if (scsInst == null) return;
            paused = ReadScsPaused(scsInst);
            slot = ReadScsSlot(scsInst);
            float fieldSpd = ReadSlotFieldSpeed(scsInst, slot);
            if (!paused)
            {
                if (!s_trainerSpeedOverride && s_customSlotsEnabled && CustomSlotSpeed(slot) <= 0.01f)
                {
                    activeSpd = 0f;
                }
                else
                {
                    float ts = ReadUnityTimeScale();
                    activeSpd = ts > 0.05f ? ts : fieldSpd;
                    if (activeSpd <= 0.01f && (!s_customSlotsEnabled || CustomSlotSpeed(slot) > 0.01f))
                        activeSpd = DefaultSlotSpeed(slot);
                }
            }
            else
            {
                if (s_customSlotsEnabled && s_customPauseSpeed > 0.05f && !IsModalPauseActive(scsInst))
                    activeSpd = s_customPauseSpeed;
                else
                    activeSpd = (s_trainerSpeedOverride && slot == s_trainerTargetSlot) ? s_trainerTargetSpeed : fieldSpd;
            }
        }

        static void ApplyManagedGameSpeed(float speed)
        {
            if (speed < 0.1f) speed = 0.1f;
            if (speed > 100f) speed = 100f;
            bool isPaused = false;
            object inst = GetSpeedControlInstance();
            if (inst != null)
            {
                EnsureSpeedControlHooked(inst);
                RestoreTrainerSpeedOverride(inst);
                int slot = speed <= 1.25f ? 0 : (speed <= 2.50f ? 1 : 2);
                if (s_customSlotsEnabled)
                {
                    if (Math.Abs(s_customSlot0Speed - speed) < 0.01f) slot = 0;
                    else if (Math.Abs(s_customSlot1Speed - speed) < 0.01f) slot = 1;
                    else if (Math.Abs(s_customSlot2Speed - speed) < 0.01f) slot = 2;
                }
                float slotBase = ReadSlotFieldSpeed(inst, slot);
                if (Math.Abs(speed - slotBase) > 0.01f)
                {
                    s_savedSlotPrevVal = slotBase;
                    s_trainerTargetSlot = slot;
                    s_trainerTargetSpeed = speed;
                    s_trainerSpeedOverride = true;
                    WriteSlotFieldSpeed(inst, slot, speed);
                }
                else
                {
                    s_trainerSpeedOverride = false;
                    s_trainerTargetSlot = -1;
                    s_savedSlotPrevVal = -1f;
                }
                s_lastKnownSpeedSlot = slot;
                s_suppressScsBtnHook = true;
                try
                {
                    if (s_mScsSetSpeed != null) s_mScsSetSpeed.Invoke(inst, new object[] { slot });
                    else if (s_fScsSpeed != null) s_fScsSpeed.SetValue(inst, slot);
                    if (s_mScsOnChanged != null) s_mScsOnChanged.Invoke(inst, null);
                }
                catch { }
                finally
                {
                    s_suppressScsBtnHook = false;
                }
                if (s_trainerSpeedOverride && Math.Abs(ReadSlotFieldSpeed(inst, slot) - speed) > 0.05f)
                    WriteSlotFieldSpeed(inst, slot, speed);
                isPaused = ReadScsPaused(inst);
            }
            if (!isPaused)
                WriteUnityTimeScale(speed);
        }

        static void InvokeScsTogglePause(object scsInst)
        {
            if (scsInst == null) return;
            try
            {
                if (s_mScsTogglePause != null) s_mScsTogglePause.Invoke(scsInst, new object[] { true });
                else if (s_mScsTogglePauseNoArg != null) s_mScsTogglePauseNoArg.Invoke(scsInst, null);
            }
            catch { }
        }

        static void ApplyCustomSpeedSlots(object scsInst, bool enabled, float pauseSpd, float s0, float s1, float s2)
        {
            pauseSpd = ClampSlotSpeedValue(pauseSpd);
            s0 = ClampSlotSpeedValue(s0);
            s1 = ClampSlotSpeedValue(s1);
            s2 = ClampSlotSpeedValue(s2);
            if (scsInst != null)
            {
                EnsureSpeedControlHooked(scsInst);
                RestoreTrainerSpeedOverride(scsInst);
            }
            s_customSlotsEnabled = enabled;
            if (!enabled)
            {
                s_customPauseSpeed = 0f;
                s_customSlot0Speed = 1f;
                s_customSlot1Speed = 2f;
                s_customSlot2Speed = 3f;
                if (scsInst != null)
                {
                    WriteSlotFieldSpeed(scsInst, 0, s_origNormSpd > 0.05f ? s_origNormSpd : 1f);
                    WriteSlotFieldSpeed(scsInst, 1, s_origFastSpd > 0.05f ? s_origFastSpd : 2f);
                    WriteSlotFieldSpeed(scsInst, 2, s_origUltraSpd > 0.05f ? s_origUltraSpd : 3f);
                }
            }
            else
            {
                s_customPauseSpeed = pauseSpd;
                s_customSlot0Speed = s0;
                s_customSlot1Speed = s1;
                s_customSlot2Speed = s2;
                if (scsInst != null)
                {
                    WriteSlotFieldSpeed(scsInst, 0, s0);
                    WriteSlotFieldSpeed(scsInst, 1, s1);
                    WriteSlotFieldSpeed(scsInst, 2, s2);
                }
            }
            if (scsInst != null)
            {
                try { if (s_mScsOnChanged != null) s_mScsOnChanged.Invoke(scsInst, null); } catch { }
            }
            SyncSpeedControlFrame();
        }

        static string CmdSpeedCtl(string arg)
        {
            SyncSpeedControlFrame();
            object inst = GetSpeedControlInstance();
            if (inst == null) return "ERR no-speed-screen";
            string sub = (arg ?? "status").Trim();
            if (string.IsNullOrEmpty(sub)) sub = "status";

            if (string.Equals(sub, "toggle_pause", StringComparison.OrdinalIgnoreCase))
            {
                InvokeScsTogglePause(inst);
            }
            else if (string.Equals(sub, "pause", StringComparison.OrdinalIgnoreCase))
            {
                bool p0; int sl0; float sp0;
                ReadSpeedControlState(inst, out p0, out sl0, out sp0);
                if (!p0) InvokeScsTogglePause(inst);
            }
            else if (string.Equals(sub, "unpause", StringComparison.OrdinalIgnoreCase))
            {
                bool p0; int sl0; float sp0;
                ReadSpeedControlState(inst, out p0, out sl0, out sp0);
                if (p0) InvokeScsTogglePause(inst);
            }
            else if (string.Equals(sub, "cycle", StringComparison.OrdinalIgnoreCase))
            {
                bool p0; int curSlot; float curSpd;
                ReadSpeedControlState(inst, out p0, out curSlot, out curSpd);
                int nextSlot = (!s_customSlotsEnabled && Math.Abs(curSpd - 1f) > 0.05f && curSpd < 1f) ? 0 : ((curSlot + 1) % 3);
                RestoreTrainerSpeedOverride(inst);
                s_lastKnownSpeedSlot = nextSlot;
                try { if (s_mScsPlaySound != null) s_mScsPlaySound.Invoke(inst, new object[] { (float)(nextSlot + 1) }); } catch { }
                s_suppressScsBtnHook = true;
                try
                {
                    if (s_mScsSetSpeed != null) s_mScsSetSpeed.Invoke(inst, new object[] { nextSlot });
                    else if (s_fScsSpeed != null) s_fScsSpeed.SetValue(inst, nextSlot);
                    if (s_mScsOnChanged != null) s_mScsOnChanged.Invoke(inst, null);
                }
                catch { }
                finally
                {
                    s_suppressScsBtnHook = false;
                }
            }
            else if (sub.StartsWith("set:", StringComparison.OrdinalIgnoreCase))
            {
                float spd;
                if (!float.TryParse(sub.Substring(4).Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out spd))
                    return "ERR bad-speed";
                ApplyManagedGameSpeed(spd);
            }
            else if (sub.StartsWith("slots:", StringComparison.OrdinalIgnoreCase))
            {
                string[] segs = sub.Substring(6).Trim().Split('|');
                if (segs.Length < 5) return "ERR bad-slots";
                int en = 0;
                float pSpd = 0f, s0 = 1f, s1 = 2f, s2 = 3f;
                int.TryParse(segs[0].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out en);
                float.TryParse(segs[1].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out pSpd);
                float.TryParse(segs[2].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out s0);
                float.TryParse(segs[3].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out s1);
                float.TryParse(segs[4].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out s2);
                ApplyCustomSpeedSlots(inst, en != 0, pSpd, s0, s1, s2);
            }

            bool paused; int slot; float activeSpd;
            ReadSpeedControlState(inst, out paused, out slot, out activeSpd);
            return string.Format(CultureInfo.InvariantCulture,
                "OK paused:{0}|speed:{1:0.##}|slot:{2}",
                paused ? "1" : "0", activeSpd, slot);
        }

        // 殖民地只读概览：周期 / 周期进度 / 存活复制人数 / 平均压力与士气 / 暂停与倍速
        static string CmdColonyInfo()
        {
            try { if (!InitInSaveReflection()) { } } catch { }

            int cycle = 0;
            double pct = 0;
            try
            {
                if (s_tGameClock != null && s_fGameClockInstance != null)
                {
                    object gc = s_fGameClockInstance.GetValue(null);
                    if (gc != null)
                    {
                        if (s_mGameClockGetCycle != null)
                        {
                            try { cycle = Convert.ToInt32(s_mGameClockGetCycle.Invoke(gc, null)); } catch { }
                        }
                        if (s_mGameClockCyclePct != null)
                        {
                            try { pct = Convert.ToDouble(s_mGameClockCyclePct.Invoke(gc, null)); } catch { }
                        }
                    }
                }
            }
            catch { }

            int dupes = 0;
            double stressSum = 0, moraleSum = 0;
            int stressN = 0, moraleN = 0;
            try
            {
                IList minions = GetLiveMinions();
                if (minions != null)
                {
                    for (int i = 0; i < minions.Count; i++)
                    {
                        object mi = minions[i];
                        if (mi == null) continue;
                        dupes++;
                        if (s_mGetComponent == null || s_tModifiers == null || s_fModAmounts == null) continue;
                        object modComp = null;
                        try { modComp = s_mGetComponent.Invoke(mi, new object[] { s_tModifiers }); } catch { }
                        if (modComp == null) continue;
                        object amounts = null;
                        try { amounts = s_fModAmounts.GetValue(modComp); } catch { }
                        if (amounts == null || s_mAmountsGet == null || s_fAmtInstValue == null) continue;

                        float sv = ReadAmountValue(amounts, "Stress");
                        if (!float.IsNaN(sv)) { stressSum += sv; stressN++; }
                        float mv = ReadAmountValue(amounts, "Morale");
                        if (!float.IsNaN(mv)) { moraleSum += mv; moraleN++; }
                    }
                }
            }
            catch { }

            double avgStress = stressN > 0 ? stressSum / stressN : -1;
            double avgMorale = moraleN > 0 ? moraleSum / moraleN : -1;

            bool paused = false;
            int spdSlot = 0;
            float activeSpd = 1f;
            try
            {
                SyncSpeedControlFrame();
                object scsInst = GetSpeedControlInstance();
                if (scsInst != null) ReadSpeedControlState(scsInst, out paused, out spdSlot, out activeSpd);
            }
            catch { }

            return string.Format(CultureInfo.InvariantCulture,
                "OK colonyinfo|cycle:{0}|pct:{1:0.##}|dupes:{2}|stress:{3:0.#}|morale:{4:0.#}|paused:{5}|speed:{6:0.##}|slot:{7}",
                cycle, pct, dupes, avgStress, avgMorale, paused ? 1 : 0, activeSpd, spdSlot);
        }

        static float ReadAmountValue(object amounts, string id)
        {
            try
            {
                object inst = s_mAmountsGet.Invoke(amounts, new object[] { id });
                if (inst == null) return float.NaN;
                object v = s_fAmtInstValue.GetValue(inst);
                if (v == null) return float.NaN;
                return Convert.ToSingle(v);
            }
            catch { return float.NaN; }
        }

        static string CmdInfoCard()
        {
            int cell;
            if (!TryGetCursorCell(out cell) || !IsValidGameCell(cell))
                return "ERR no-cell";
            int gridW = 0, gridC = 0;
            ReadGridDims(out gridW, out gridC);
            if (gridW <= 0 || cell >= gridC) return "ERR grid";

            int x = cell % gridW;
            int y = cell / gridW;
            byte[] worldIdx = s_fGridWorldIdx != null ? (s_fGridWorldIdx.GetValue(null) as byte[]) : null;
            int wid = (worldIdx != null && cell < worldIdx.Length && worldIdx[cell] != 255) ? worldIdx[cell] : 0;
            int ox, oy;
            string wname = SanitizeFieldToken(GetWorldDisplayNameSafe(wid, out ox, out oy));
            int dispX = (x >= ox) ? (x - ox) : x;
            int dispY = (y >= oy) ? (y - oy) : y;

            string elemName = "未知", elemId = "";
            int state = 0;
            float massKg = 0f, tempC = 0f;
            if (s_fGridElemIdx != null && s_mGridGetElemIdx != null && s_fGridMass != null && s_mGridGetMass != null
                && s_fGridTemp != null && s_mGridGetTemp != null && s_fElements != null)
            {
                try
                {
                    object idxerElem = s_fGridElemIdx.GetValue(null);
                    object idxerMass = s_fGridMass.GetValue(null);
                    object idxerTemp = s_fGridTemp.GetValue(null);
                    object[] arg1 = new object[] { cell };
                    ushort eIdx = FastElemIdx(cell, idxerElem, arg1);
                    massKg = FastMass(cell, idxerMass, arg1);
                    float tempK = FastTemp(cell, idxerTemp, arg1);
                    tempC = tempK > 0f ? (tempK - 273.15f) : 0f;
                    IList elems = s_fElements.GetValue(null) as IList;
                    if (elems != null && eIdx < elems.Count && elems[eIdx] != null)
                    {
                        object eo = elems[eIdx];
                        object eid = s_fElemId != null ? s_fElemId.GetValue(eo) : null;
                        elemId = eid != null ? SanitizeFieldToken(eid.ToString()) : "";
                        string en = s_mElemGetName != null ? (s_mElemGetName.Invoke(eo, null) as string) : elemId;
                        elemName = SanitizeFieldToken(string.IsNullOrEmpty(en) ? elemId : en);
                        if (s_fElemState != null) state = Convert.ToInt32(s_fElemState.GetValue(eo)) & 3;
                    }
                }
                catch { }
            }

            string germName = "无";
            int germCount = 0;
            try
            {
                if (s_fGridDisIdx != null && s_mGridGetDisIdx != null && s_fGridDisCnt != null && s_mGridGetDisCnt != null)
                {
                    byte dIdx = (byte)s_mGridGetDisIdx.Invoke(s_fGridDisIdx.GetValue(null), new object[] { cell });
                    int dCnt = (int)s_mGridGetDisCnt.Invoke(s_fGridDisCnt.GetValue(null), new object[] { cell });
                    if (dCnt > 0 && dIdx != 255)
                    {
                        germName = ReadDiseaseName(dIdx);
                        germCount = dCnt;
                    }
                }
            }
            catch { }

            int lux = 0;
            try
            {
                int[] lcs = s_fGridLightCount != null ? (s_fGridLightCount.GetValue(null) as int[]) : null;
                if (lcs != null && cell < lcs.Length) lux = lcs[cell];
            }
            catch { }
            float rads = FastRad(cell);

            string bldName = "", bldId = "", bldOp = "", bldPower = "", bldItems = "";
            object bldObj = ReadGridObjectAt(cell, s_layerBuilding) ?? ReadGridObjectAt(cell, s_layerFoundation);
            if (IsUnityAlive(bldObj))
            {
                bldId = SanitizeFieldToken(ReadPrefabName(bldObj));
                bldName = SanitizeFieldToken(ReadBuildingDisplayName(bldObj, bldId));
                try
                {
                    if (s_tOperational != null && s_mOpIsOperational != null)
                    {
                        object op = GetUnityComponent(bldObj, s_tOperational);
                        if (IsUnityAlive(op))
                            bldOp = ((bool)s_mOpIsOperational.Invoke(op, null)) ? "运行中" : "未运行";
                    }
                }
                catch { }
                try
                {
                    if (s_tEnergyConsumer != null)
                    {
                        object ec = GetUnityComponent(bldObj, s_tEnergyConsumer);
                        if (IsUnityAlive(ec))
                        {
                            float wUsed = s_mEcWattsUsed != null ? Convert.ToSingle(s_mEcWattsUsed.Invoke(ec, null)) : 0f;
                            float wNeed = s_mEcWattsNeeded != null ? Convert.ToSingle(s_mEcWattsNeeded.Invoke(ec, null)) : 0f;
                            bool pwr = s_mEcIsPowered != null && (bool)s_mEcIsPowered.Invoke(ec, null);
                            bldPower = string.Format(CultureInfo.InvariantCulture, "用电 {0:0}/{1:0} W ({2})", wUsed, wNeed, pwr ? "供电" : "断电");
                        }
                    }
                }
                catch { }
                try
                {
                    if (string.IsNullOrEmpty(bldPower) && s_tGenerator != null)
                    {
                        object gen = GetUnityComponent(bldObj, s_tGenerator);
                        if (IsUnityAlive(gen))
                        {
                            float wr = s_mGenRating != null ? Convert.ToSingle(s_mGenRating.Invoke(gen, null)) : 0f;
                            float j = s_mGenJoules != null ? Convert.ToSingle(s_mGenJoules.Invoke(gen, null)) : 0f;
                            float c = s_mGenCap != null ? Convert.ToSingle(s_mGenCap.Invoke(gen, null)) : 0f;
                            bldPower = string.Format(CultureInfo.InvariantCulture, "发电 {0:0} W · 储电 {1:0}/{2:0} J", wr, j, c);
                        }
                    }
                }
                catch { }
                try
                {
                    if (s_tBattery != null)
                    {
                        object bat = GetUnityComponent(bldObj, s_tBattery);
                        if (IsUnityAlive(bat))
                        {
                            float j = s_mBatJoules != null ? Convert.ToSingle(s_mBatJoules.Invoke(bat, null)) : 0f;
                            float c = s_mBatCap != null ? Convert.ToSingle(s_mBatCap.Invoke(bat, null)) : 0f;
                            float pct = s_mBatPct != null ? Convert.ToSingle(s_mBatPct.Invoke(bat, null)) * 100f : 0f;
                            string bStr = string.Format(CultureInfo.InvariantCulture, "电池 {0:0}/{1:0} J ({2:0.#}%)", j, c, pct);
                            bldPower = string.IsNullOrEmpty(bldPower) ? bStr : (bldPower + "；" + bStr);
                        }
                    }
                }
                catch { }
                try
                {
                    if (s_tStorage != null && s_fStorageItems != null)
                    {
                        object st = GetUnityComponent(bldObj, s_tStorage);
                        IList sitems = IsUnityAlive(st) ? (s_fStorageItems.GetValue(st) as IList) : null;
                        if (sitems != null && sitems.Count > 0)
                        {
                            Dictionary<string, float> byName = new Dictionary<string, float>(StringComparer.Ordinal);
                            for (int i = 0; i < sitems.Count; i++)
                            {
                                object go = sitems[i];
                                if (!IsUnityAlive(go)) continue;
                                object pe = s_tPrimaryElem != null ? GetUnityComponent(go, s_tPrimaryElem) : null;
                                float mKg = (IsUnityAlive(pe) && s_pPeMass != null) ? Convert.ToSingle(s_pPeMass.GetValue(pe, null)) : 0f;
                                string nm = SanitizeFieldToken(ReadBuildingDisplayName(go, ReadPrefabName(go)));
                                if (string.IsNullOrEmpty(nm)) nm = "物品";
                                float prev;
                                byName[nm] = (byName.TryGetValue(nm, out prev) ? prev : 0f) + mKg;
                            }
                            List<string> chunks = new List<string>();
                            foreach (KeyValuePair<string, float> kv in byName)
                            {
                                chunks.Add(string.Format(CultureInfo.InvariantCulture, "{0}:{1:0.##}kg", kv.Key, kv.Value));
                                if (chunks.Count >= 6) break;
                            }
                            bldItems = string.Join("^", chunks.ToArray());
                        }
                    }
                }
                catch { }
            }

            string logicStr = "";
            try
            {
                object game = GetGameInstance();
                object lcm = (game != null && s_fGameLogicMgr != null) ? s_fGameLogicMgr.GetValue(game) : null;
                object net = (lcm != null && s_mLcmGetNetForCell != null) ? s_mLcmGetNetForCell.Invoke(lcm, new object[] { cell }) : null;
                if (net != null && s_mLcnOutVal != null)
                {
                    int netId = s_fNetId != null ? Convert.ToInt32(s_fNetId.GetValue(net)) : 0;
                    int outVal = Convert.ToInt32(s_mLcnOutVal.Invoke(net, null));
                    int bits = s_mLcnBitsUsed != null ? Convert.ToInt32(s_mLcnBitsUsed.Invoke(net, null)) : 1;
                    int wc = s_mLcnWireCount != null ? Convert.ToInt32(s_mLcnWireCount.Invoke(net, null)) : 0;
                    logicStr = string.Format(CultureInfo.InvariantCulture, "网络#{0}({1}位) · 输出 {2} · 线长 {3}", netId, bits, outVal, wc);
                }
            }
            catch { }

            string entitiesStr = "";
            try
            {
                List<string> ents = new List<string>();
                object mObj = ReadGridObjectAt(cell, s_layerMinion);
                if (IsUnityAlive(mObj)) ents.Add("复制人:" + SanitizeFieldToken(ReadBuildingDisplayName(mObj, ReadPrefabName(mObj))));
                object cObj = ReadGridObjectAt(cell, s_layerCritter);
                if (IsUnityAlive(cObj)) ents.Add("小动物:" + SanitizeFieldToken(ReadBuildingDisplayName(cObj, ReadPrefabName(cObj))));
                object pObj = ReadGridObjectAt(cell, s_layerPlant);
                if (IsUnityAlive(pObj)) ents.Add("植物:" + SanitizeFieldToken(ReadBuildingDisplayName(pObj, ReadPrefabName(pObj))));
                object pkHead = ReadGridObjectAt(cell, s_layerPickupables);
                if (IsUnityAlive(pkHead)) ents.Add("碎片:" + SanitizeFieldToken(ReadBuildingDisplayName(pkHead, ReadPrefabName(pkHead))));
                entitiesStr = string.Join("^", ents.ToArray());
            }
            catch { }

            string roomName = "";
            int roomCells = 0;
            try
            {
                object gameForRoom = GetGameInstance();
                object prober = (gameForRoom != null && s_fGameRoomProber != null) ? s_fGameRoomProber.GetValue(gameForRoom) : null;
                if (prober != null && s_mRpGetCavityForCell != null)
                {
                    object cav = s_mRpGetCavityForCell.Invoke(prober, new object[] { cell });
                    if (cav != null)
                    {
                        if (s_pCavNumCells != null)
                        {
                            try { roomCells = Convert.ToInt32(s_pCavNumCells.GetValue(cav, null)); } catch { }
                        }
                        object room = s_fCavRoom != null ? s_fCavRoom.GetValue(cav) : null;
                        if (room != null && s_mRoomGetProperName != null)
                        {
                            string rn = s_mRoomGetProperName.Invoke(room, null) as string;
                            if (!string.IsNullOrEmpty(rn)) roomName = SanitizeFieldToken(rn);
                        }
                    }
                }
            }
            catch { }

            return string.Format(CultureInfo.InvariantCulture,
                "OK infocard|{0}|{1},{2}|{3}|{4}|{5}|{6:0.###}|{7:0.##}|{8}|{9}|{10}|{11:0.#}|{12}|{13}|{14}|{15}|{16}|{17}|{18}|{19}|{20}",
                wid, dispX, dispY, wname, elemName, state, massKg, tempC,
                germName, germCount, lux, rads,
                bldName, bldId, bldOp, bldPower, bldItems, logicStr, entitiesStr,
                roomName, roomCells);
        }

        static string CmdGasSnap(string arg)
        {
            string[] ps = (arg ?? "").Split('|');
            if (ps.Length < 3) return "ERR args";
            int reqWorld = -1, step = 2;
            int.TryParse(ps[0].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out reqWorld);
            int.TryParse(ps[1].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out step);
            step = Math.Max(1, Math.Min(4, step));
            string outPath = ps[2].Trim();
            if (string.IsNullOrEmpty(outPath)) return "ERR empty-path";

            if (s_fGridW == null || s_fGridC == null || s_fGridElemIdx == null || s_mGridGetElemIdx == null
                || s_fGridMass == null || s_mGridGetMass == null || s_fGridTemp == null || s_mGridGetTemp == null || s_fElements == null)
                return "ERR no-grid-api";

            List<OverlayWorldBox> worlds = CollectOverlayWorlds();
            if (worlds.Count == 0) return "ERR no-world";
            OverlayWorldBox target = PickOverlayWorld(reqWorld, worlds);

            int gridW = (int)s_fGridW.GetValue(null);
            int gridC = (int)s_fGridC.GetValue(null);
            byte[] vis = s_fGridVisible != null ? (s_fGridVisible.GetValue(null) as byte[]) : null;
            object boxIdxer = s_fGridElemIdx.GetValue(null);
            object boxMass = s_fGridMass.GetValue(null);
            object boxTemp = s_fGridTemp.GetValue(null);
            object[] arg1 = new object[1];

            IList elems;
            string[] elemIds, elemNames;
            byte[] elemStates, rgbR, rgbG, rgbB;
            BuildElementLookup(out elems, out elemIds, out elemNames, out elemStates, out rgbR, out rgbG, out rgbB);

            int sw = Math.Max(1, (target.W + step - 1) / step);
            int sh = Math.Max(1, (target.H + step - 1) / step);
            Dictionary<int, double> gasTotalsKg = new Dictionary<int, double>();
            Dictionary<int, double> liquidTotalsKg = new Dictionary<int, double>();
            string tmpPath = outPath + ".tmp";
            System.Diagnostics.Stopwatch watch = System.Diagnostics.Stopwatch.StartNew();

            using (MemoryStream ms = new MemoryStream(sw * sh * 12 + 4096))
            using (BinaryWriter bw = new BinaryWriter(ms, Encoding.UTF8))
            {
                bw.Write(new byte[] { (byte)'O', (byte)'N', (byte)'I', (byte)'G' });
                bw.Write((int)2);
                bw.Write(target.Id);
                bw.Write(target.Name ?? "");
                bw.Write(target.OffX);
                bw.Write(target.OffY);
                bw.Write(target.W);
                bw.Write(target.H);
                bw.Write(step);
                bw.Write(sw);
                bw.Write(sh);

                bw.Write(worlds.Count);
                for (int i = 0; i < worlds.Count; i++)
                {
                    bw.Write(worlds[i].Id);
                    bw.Write(worlds[i].Name ?? "");
                    bw.Write(worlds[i].W);
                    bw.Write(worlds[i].H);
                }

                bw.Write(elemIds.Length);
                for (int i = 0; i < elemIds.Length; i++)
                {
                    bw.Write(elemIds[i] ?? "");
                    bw.Write(elemNames[i] ?? "");
                    bw.Write(elemStates[i]);
                    bw.Write(rgbR[i]);
                    bw.Write(rgbG[i]);
                    bw.Write(rgbB[i]);
                }

                long cellsOffset = ms.Position;
                for (int sy = 0; sy < sh; sy++)
                {
                    int gy = target.OffY + sy * step;
                    for (int sx = 0; sx < sw; sx++)
                    {
                        int gx = target.OffX + sx * step;
                        int cell = gy * gridW + gx;
                        if (cell < 0 || cell >= gridC || gx < 0 || gx >= gridW)
                        {
                            bw.Write((byte)0); bw.Write((ushort)0); bw.Write(0f); bw.Write(0f);
                            continue;
                        }
                        bool revealed = FastRevealed(cell) || (vis != null && cell < vis.Length && vis[cell] > 0);
                        if (!revealed)
                        {
                            bw.Write((byte)0); bw.Write((ushort)0); bw.Write(0f); bw.Write(0f);
                            continue;
                        }
                        ushort ei = FastElemIdx(cell, boxIdxer, arg1);
                        float mass = FastMass(cell, boxMass, arg1);
                        float tk = FastTemp(cell, boxTemp, arg1);
                        float tc = tk > 0f ? (tk - 273.15f) : 0f;
                        byte st = ei < elemStates.Length ? elemStates[ei] : (byte)0;
                        byte kind = (byte)(st == 0 ? 1 : (st == 1 ? 2 : (st == 3 ? 3 : 4)));
                        if (kind == 2 && mass > 0f)
                        {
                            double prev;
                            gasTotalsKg[ei] = (gasTotalsKg.TryGetValue(ei, out prev) ? prev : 0.0) + mass * step * step;
                        }
                        else if (kind == 4 && mass > 0f)
                        {
                            double prevL;
                            liquidTotalsKg[ei] = (liquidTotalsKg.TryGetValue(ei, out prevL) ? prevL : 0.0) + mass * step * step;
                        }
                        bw.Write(kind);
                        bw.Write(ei);
                        bw.Write(mass);
                        bw.Write(tc);
                    }
                }
                long afterCells = ms.Position;
                bw.Write(gasTotalsKg.Count);
                foreach (KeyValuePair<int, double> kv in gasTotalsKg)
                {
                    bw.Write((ushort)kv.Key);
                    bw.Write((float)kv.Value);
                }
                bw.Write(liquidTotalsKg.Count);
                foreach (KeyValuePair<int, double> kv in liquidTotalsKg)
                {
                    bw.Write((ushort)kv.Key);
                    bw.Write((float)kv.Value);
                }
                bw.Flush();
                string dir = Path.GetDirectoryName(tmpPath);
                if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir)) Directory.CreateDirectory(dir);
                File.WriteAllBytes(tmpPath, ms.ToArray());
                CommitTempFile(tmpPath, outPath);
                if (afterCells < cellsOffset) return "ERR io";
            }

            watch.Stop();
            return string.Format(CultureInfo.InvariantCulture,
                "OK gassnap|{0}|samples:{1}|gases:{2}|liquids:{3}|ms:{4}", outPath, sw * sh, gasTotalsKg.Count, liquidTotalsKg.Count, watch.ElapsedMilliseconds);
        }

        static string CmdMapSnap(string arg)
        {
            string[] ps = (arg ?? "").Split('|');
            if (ps.Length < 3) return "ERR args";
            int reqWorld = -1, step = 2;
            int.TryParse(ps[0].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out reqWorld);
            int.TryParse(ps[1].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out step);
            step = Math.Max(1, Math.Min(4, step));
            string outPath = ps[2].Trim();
            if (string.IsNullOrEmpty(outPath)) return "ERR empty-path";

            if (s_fGridW == null || s_fGridC == null || s_fGridElemIdx == null || s_mGridGetElemIdx == null
                || s_fGridTemp == null || s_mGridGetTemp == null || s_fElements == null)
                return "ERR no-grid-api";

            List<OverlayWorldBox> worlds = CollectOverlayWorlds();
            if (worlds.Count == 0) return "ERR no-world";
            OverlayWorldBox target = PickOverlayWorld(reqWorld, worlds);

            int gridW = (int)s_fGridW.GetValue(null);
            int gridC = (int)s_fGridC.GetValue(null);
            byte[] vis = s_fGridVisible != null ? (s_fGridVisible.GetValue(null) as byte[]) : null;
            byte[] worldIdx = s_fGridWorldIdx != null ? (s_fGridWorldIdx.GetValue(null) as byte[]) : null;
            object boxIdxer = s_fGridElemIdx.GetValue(null);
            object boxTemp = s_fGridTemp.GetValue(null);
            object boxMass = s_fGridMass != null ? s_fGridMass.GetValue(null) : null;
            bool hasMass = boxMass != null && (s_fnGridMass != null || s_mGridGetMass != null);
            object[] arg1 = new object[1];

            IList elems;
            string[] elemIds, elemNames;
            byte[] elemStates, rgbR, rgbG, rgbB;
            BuildElementLookup(out elems, out elemIds, out elemNames, out elemStates, out rgbR, out rgbG, out rgbB);

            int buildingCount = 0;
            IList blds = GetComponentItems(s_fCompBuildingCompletes);
            if (blds != null)
            {
                for (int i = 0; i < blds.Count; i++)
                {
                    if (blds[i] != null && ReadObjWorldId(blds[i], worldIdx, gridW, gridC) == target.Id)
                        buildingCount++;
                }
            }

            List<int> gIds = new List<int>(), gX = new List<int>(), gY = new List<int>();
            List<string> gNames = new List<string>();
            List<object> geysers = CollectAllLiveGeysers();
            for (int i = 0; i < geysers.Count; i++)
            {
                object g = geysers[i];
                if (g == null || ReadObjWorldId(g, worldIdx, gridW, gridC) != target.Id) continue;
                int c = ReadObjCell(g, gridW, gridC);
                if (c < 0) continue;
                gIds.Add(GetUnityInstanceId(g));
                gNames.Add(ReadBuildingDisplayName(g, ReadPrefabName(g)));
                gX.Add((c % gridW) - target.OffX);
                gY.Add((c / gridW) - target.OffY);
            }

            List<string> dNames = new List<string>();
            List<byte> dBio = new List<byte>();
            List<int> dX = new List<int>(), dY = new List<int>();
            IList minions = GetLiveMinions();
            if (minions != null)
            {
                for (int i = 0; i < minions.Count; i++)
                {
                    object m = minions[i];
                    if (m == null || ReadObjWorldId(m, worldIdx, gridW, gridC) != target.Id) continue;
                    int c = ReadObjCell(m, gridW, gridC);
                    if (c < 0) continue;
                    string mdl;
                    string dname = SanitizeFieldToken(GetDupeNameAndModel(m, out mdl));
                    dNames.Add(string.IsNullOrEmpty(dname) ? "复制人" : dname);
                    dBio.Add((byte)((mdl != null && mdl.IndexOf("Bionic", StringComparison.OrdinalIgnoreCase) >= 0) ? 1 : 0));
                    dX.Add((c % gridW) - target.OffX);
                    dY.Add((c / gridW) - target.OffY);
                }
            }

            int sw = Math.Max(1, (target.W + step - 1) / step);
            int sh = Math.Max(1, (target.H + step - 1) / step);
            string tmpPath = outPath + ".tmp";
            System.Diagnostics.Stopwatch watch = System.Diagnostics.Stopwatch.StartNew();

            using (MemoryStream ms = new MemoryStream(sw * sh * 11 + 4096))
            using (BinaryWriter bw = new BinaryWriter(ms, Encoding.UTF8))
            {
                bw.Write(new byte[] { (byte)'O', (byte)'N', (byte)'I', (byte)'M' });
                bw.Write((int)2);
                bw.Write(target.Id);
                bw.Write(target.Name ?? "");
                bw.Write(target.OffX);
                bw.Write(target.OffY);
                bw.Write(target.W);
                bw.Write(target.H);
                bw.Write(step);
                bw.Write(sw);
                bw.Write(sh);
                bw.Write(buildingCount);

                bw.Write(worlds.Count);
                for (int i = 0; i < worlds.Count; i++)
                {
                    bw.Write(worlds[i].Id);
                    bw.Write(worlds[i].Name ?? "");
                    bw.Write(worlds[i].W);
                    bw.Write(worlds[i].H);
                }

                bw.Write(elemIds.Length);
                for (int i = 0; i < elemIds.Length; i++)
                {
                    bw.Write(elemIds[i] ?? "");
                    bw.Write(elemNames[i] ?? "");
                    bw.Write(elemStates[i]);
                    bw.Write(rgbR[i]);
                    bw.Write(rgbG[i]);
                    bw.Write(rgbB[i]);
                }

                bw.Write((byte)1);

                for (int sy = 0; sy < sh; sy++)
                {
                    int gy = target.OffY + sy * step;
                    for (int sx = 0; sx < sw; sx++)
                    {
                        int gx = target.OffX + sx * step;
                        int cell = gy * gridW + gx;
                        if (cell < 0 || cell >= gridC || gx < 0 || gx >= gridW)
                        {
                            bw.Write((byte)0); bw.Write((byte)0); bw.Write((byte)14); bw.Write((byte)16); bw.Write((byte)21); bw.Write(0f);
                            bw.Write((ushort)0); bw.Write(0f);
                            continue;
                        }
                        byte rev = (byte)((FastRevealed(cell) || (vis != null && cell < vis.Length && vis[cell] > 0)) ? 1 : 0);
                        ushort ei = FastElemIdx(cell, boxIdxer, arg1);
                        float tk = FastTemp(cell, boxTemp, arg1);
                        float tc = tk > 0f ? (tk - 273.15f) : 0f;
                        byte st = ei < elemStates.Length ? elemStates[ei] : (byte)0;
                        bw.Write(rev);
                        bw.Write(st);
                        bw.Write(ei < rgbR.Length ? rgbR[ei] : (byte)40);
                        bw.Write(ei < rgbG.Length ? rgbG[ei] : (byte)45);
                        bw.Write(ei < rgbB.Length ? rgbB[ei] : (byte)55);
                        bw.Write(tc);
                        bw.Write(ei);
                        bw.Write(hasMass ? FastMass(cell, boxMass, arg1) : 0f);
                    }
                }

                bw.Write(gIds.Count);
                for (int i = 0; i < gIds.Count; i++)
                {
                    bw.Write(gIds[i]);
                    bw.Write(gNames[i] ?? "");
                    bw.Write(gX[i]);
                    bw.Write(gY[i]);
                }

                bw.Write(dNames.Count);
                for (int i = 0; i < dNames.Count; i++)
                {
                    bw.Write(dNames[i] ?? "");
                    bw.Write(dBio[i]);
                    bw.Write(dX[i]);
                    bw.Write(dY[i]);
                }

                bw.Flush();
                string dir = Path.GetDirectoryName(tmpPath);
                if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir)) Directory.CreateDirectory(dir);
                File.WriteAllBytes(tmpPath, ms.ToArray());
                CommitTempFile(tmpPath, outPath);
            }

            watch.Stop();
            return string.Format(CultureInfo.InvariantCulture,
                "OK mapsnap|{0}|samples:{1}|geysers:{2}|dupes:{3}|ms:{4}",
                outPath, sw * sh, gIds.Count, dNames.Count, watch.ElapsedMilliseconds);
        }

        static string CmdAutoSnap(string arg)
        {
            string[] ps = (arg ?? "").Split('|');
            if (ps.Length < 2) return "ERR args";
            int reqWorld = -1;
            int.TryParse(ps[0].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out reqWorld);
            string outPath = ps[1].Trim();
            if (string.IsNullOrEmpty(outPath)) return "ERR empty-path";

            object game = GetGameInstance();
            object sys = (game != null && s_fGameLogicSys != null) ? s_fGameLogicSys.GetValue(game) : null;
            if (sys == null) return "ERR no-logic-sys";
            if (s_mSysGetNetworks == null) s_mSysGetNetworks = sys.GetType().GetMethod("GetNetworks", ALL, null, Type.EmptyTypes, null);
            IList nets = s_mSysGetNetworks != null ? (s_mSysGetNetworks.Invoke(sys, null) as IList) : null;
            if (nets == null) return "ERR no-networks";

            List<OverlayWorldBox> worlds = CollectOverlayWorlds();
            if (worlds.Count == 0) return "ERR no-world";
            OverlayWorldBox target = PickOverlayWorld(reqWorld, worlds);

            int gridW = 0, gridC = 0;
            ReadGridDims(out gridW, out gridC);
            if (gridW <= 0) return "ERR grid";

            System.Diagnostics.Stopwatch watch = System.Diagnostics.Stopwatch.StartNew();
            string tmpPath = outPath + ".tmp";

            using (MemoryStream ms = new MemoryStream(8192))
            using (BinaryWriter bw = new BinaryWriter(ms, Encoding.UTF8))
            {
                bw.Write(new byte[] { (byte)'O', (byte)'N', (byte)'I', (byte)'A' });
                bw.Write((int)1);
                bw.Write(target.Id);
                bw.Write(target.Name ?? "");
                bw.Write(target.OffX);
                bw.Write(target.OffY);
                bw.Write(target.W);
                bw.Write(target.H);

                bw.Write(worlds.Count);
                for (int i = 0; i < worlds.Count; i++)
                {
                    bw.Write(worlds[i].Id);
                    bw.Write(worlds[i].Name ?? "");
                    bw.Write(worlds[i].W);
                    bw.Write(worlds[i].H);
                }

                // Collect networks belonging to target world (readonly!)
                List<object> keptNets = new List<object>();
                for (int i = 0; i < nets.Count; i++)
                {
                    object net = nets[i];
                    if (net == null) continue;
                    bool inWorld = false;
                    try
                    {
                        if (s_fLcnWireGroups != null && s_mLwGetNetCell != null)
                        {
                            Array wgs = s_fLcnWireGroups.GetValue(net) as Array;
                            if (wgs != null)
                            {
                                for (int g = 0; g < wgs.Length && !inWorld; g++)
                                {
                                    IList wires = wgs.GetValue(g) as IList;
                                    if (wires == null || wires.Count == 0) continue;
                                    int c = (int)s_mLwGetNetCell.Invoke(wires[0], null);
                                    if (c >= 0 && c < gridC)
                                    {
                                        int wx = c % gridW;
                                        int wy = c / gridW;
                                        if (wx >= target.OffX && wx < target.OffX + target.W && wy >= target.OffY && wy < target.OffY + target.H)
                                            inWorld = true;
                                    }
                                }
                            }
                        }
                        if (!inWorld && s_mLcnSenders != null && s_mSenderCell != null)
                        {
                            IList senders = s_mLcnSenders.Invoke(net, null) as IList;
                            if (senders != null && senders.Count > 0)
                            {
                                int c = (int)s_mSenderCell.Invoke(senders[0], null);
                                if (c >= 0 && c < gridC)
                                {
                                    int wx = c % gridW;
                                    int wy = c / gridW;
                                    if (wx >= target.OffX && wx < target.OffX + target.W && wy >= target.OffY && wy < target.OffY + target.H)
                                        inWorld = true;
                                }
                            }
                        }
                    }
                    catch { }
                    if (inWorld) keptNets.Add(net);
                }

                bw.Write(keptNets.Count);
                for (int i = 0; i < keptNets.Count; i++)
                {
                    object net = keptNets[i];
                    int netId = s_fNetId != null ? Convert.ToInt32(s_fNetId.GetValue(net)) : (i + 1);
                    int outVal = s_mLcnOutVal != null ? Convert.ToInt32(s_mLcnOutVal.Invoke(net, null)) : 0;
                    int bitsUsed = s_mLcnBitsUsed != null ? Convert.ToInt32(s_mLcnBitsUsed.Invoke(net, null)) : 1;
                    int wireCnt = s_mLcnWireCount != null ? Convert.ToInt32(s_mLcnWireCount.Invoke(net, null)) : 0;
                    object ovWire = s_fLcnOverloadedWire != null ? s_fLcnOverloadedWire.GetValue(net) : null;
                    byte overloaded = (byte)(IsUnityAlive(ovWire) ? 1 : 0);

                    bw.Write(netId);
                    bw.Write(outVal);
                    bw.Write(bitsUsed);
                    bw.Write(overloaded);
                    bw.Write(wireCnt);

                    List<int> wXs = new List<int>(), wYs = new List<int>();
                    List<byte> wRib = new List<byte>();
                    if (s_fLcnWireGroups != null && s_mLwGetNetCell != null)
                    {
                        Array wgs = s_fLcnWireGroups.GetValue(net) as Array;
                        if (wgs != null)
                        {
                            for (int g = 0; g < wgs.Length; g++)
                            {
                                IList wires = wgs.GetValue(g) as IList;
                                if (wires == null) continue;
                                byte isRib = (byte)(g > 0 ? 1 : 0);
                                for (int w = 0; w < wires.Count; w++)
                                {
                                    object wire = wires[w];
                                    if (!IsUnityAlive(wire)) continue;
                                    try
                                    {
                                        int c = (int)s_mLwGetNetCell.Invoke(wire, null);
                                        if (c < 0 || c >= gridC) continue;
                                        byte rib = isRib;
                                        if (rib == 0 && s_fLwMaxBitDepth != null && Convert.ToInt32(s_fLwMaxBitDepth.GetValue(wire)) > 0)
                                            rib = 1;
                                        wXs.Add((c % gridW) - target.OffX);
                                        wYs.Add((c / gridW) - target.OffY);
                                        wRib.Add(rib);
                                    }
                                    catch { }
                                }
                            }
                        }
                    }
                    bw.Write(wXs.Count);
                    for (int k = 0; k < wXs.Count; k++)
                    {
                        bw.Write(wXs[k]);
                        bw.Write(wYs[k]);
                        bw.Write(wRib[k]);
                    }

                    IList senders = s_mLcnSenders != null ? (s_mLcnSenders.Invoke(net, null) as IList) : null;
                    List<int> sXs = new List<int>(), sYs = new List<int>(), sVs = new List<int>();
                    List<string> sNs = new List<string>();
                    if (senders != null && s_mSenderCell != null)
                    {
                        for (int k = 0; k < senders.Count; k++)
                        {
                            object sd = senders[k];
                            if (sd == null) continue;
                            try
                            {
                                int c = (int)s_mSenderCell.Invoke(sd, null);
                                int v = s_mSenderVal != null ? Convert.ToInt32(s_mSenderVal.Invoke(sd, null)) : 0;
                                if (c < 0 || c >= gridC) continue;
                                sXs.Add((c % gridW) - target.OffX);
                                sYs.Add((c / gridW) - target.OffY);
                                sVs.Add(v);
                                sNs.Add(ReadLogicEndpointName(sd, c, "发送端"));
                            }
                            catch { }
                        }
                    }
                    bw.Write(sXs.Count);
                    for (int k = 0; k < sXs.Count; k++)
                    {
                        bw.Write(sXs[k]);
                        bw.Write(sYs[k]);
                        bw.Write(sVs[k]);
                        bw.Write(sNs[k] ?? "");
                    }

                    IList receivers = s_mLcnReceivers != null ? (s_mLcnReceivers.Invoke(net, null) as IList) : null;
                    List<int> rXs = new List<int>(), rYs = new List<int>();
                    List<string> rNs = new List<string>();
                    if (receivers != null && s_mReceiverCell != null)
                    {
                        for (int k = 0; k < receivers.Count; k++)
                        {
                            object rc = receivers[k];
                            if (rc == null) continue;
                            try
                            {
                                int c = (int)s_mReceiverCell.Invoke(rc, null);
                                if (c < 0 || c >= gridC) continue;
                                rXs.Add((c % gridW) - target.OffX);
                                rYs.Add((c / gridW) - target.OffY);
                                rNs.Add(ReadLogicEndpointName(rc, c, "接收端"));
                            }
                            catch { }
                        }
                    }
                    bw.Write(rXs.Count);
                    for (int k = 0; k < rXs.Count; k++)
                    {
                        bw.Write(rXs[k]);
                        bw.Write(rYs[k]);
                        bw.Write(rNs[k] ?? "");
                    }
                }

                bw.Flush();
                string dir = Path.GetDirectoryName(tmpPath);
                if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir)) Directory.CreateDirectory(dir);
                File.WriteAllBytes(tmpPath, ms.ToArray());
                CommitTempFile(tmpPath, outPath);
            }

            watch.Stop();
            return string.Format(CultureInfo.InvariantCulture,
                "OK autosnap|{0}|nets:{1}|ms:{2}", outPath, nets.Count, watch.ElapsedMilliseconds);
        }

        // ==================== Headless Standalone Worker (ONIWorldGenWorker.exe) ====================

        sealed class BuiltInGeyserRow
        {
            public string RawId, ElemName, ReqDlc;
            public int Shape;
            public float Temp, MinR, MaxR, MaxP, MinIL, MaxIL, MinIP, MaxIP, MinYL, MaxYL, MinYP, MaxYP, GTemp;
            public bool IsGeneric;
        }

        static readonly BuiltInGeyserRow[] s_builtInGeysers = new BuiltInGeyserRow[]
        {
            new BuiltInGeyserRow { RawId = "steam", ElemName = "Steam", Shape = 0, Temp = 383.15f, MinR = 1000f, MaxR = 2000f, MaxP = 5f, MinIL = 60f, MaxIL = 1140f, MinIP = 0.1f, MaxIP = 0.9f, MinYL = 15000f, MaxYL = 135000f, MinYP = 0.4f, MaxYP = 0.8f, GTemp = 372.15f, ReqDlc = "", IsGeneric = true },
            new BuiltInGeyserRow { RawId = "hot_steam", ElemName = "Steam", Shape = 0, Temp = 773.15f, MinR = 500f, MaxR = 1000f, MaxP = 5f, MinIL = 60f, MaxIL = 1140f, MinIP = 0.1f, MaxIP = 0.9f, MinYL = 15000f, MaxYL = 135000f, MinYP = 0.4f, MaxYP = 0.8f, GTemp = 372.15f, ReqDlc = "", IsGeneric = true },
            new BuiltInGeyserRow { RawId = "hot_water", ElemName = "Water", Shape = 1, Temp = 368.15f, MinR = 2000f, MaxR = 4000f, MaxP = 500f, MinIL = 60f, MaxIL = 1140f, MinIP = 0.1f, MaxIP = 0.9f, MinYL = 15000f, MaxYL = 135000f, MinYP = 0.4f, MaxYP = 0.8f, GTemp = 372.15f, ReqDlc = "", IsGeneric = true },
            new BuiltInGeyserRow { RawId = "slush_water", ElemName = "DirtyWater", Shape = 1, Temp = 263.15f, MinR = 1000f, MaxR = 2000f, MaxP = 500f, MinIL = 60f, MaxIL = 1140f, MinIP = 0.1f, MaxIP = 0.9f, MinYL = 15000f, MaxYL = 135000f, MinYP = 0.4f, MaxYP = 0.8f, GTemp = 263f, ReqDlc = "", IsGeneric = true },
            new BuiltInGeyserRow { RawId = "filthy_water", ElemName = "DirtyWater", Shape = 1, Temp = 303.15f, MinR = 2000f, MaxR = 4000f, MaxP = 500f, MinIL = 60f, MaxIL = 1140f, MinIP = 0.1f, MaxIP = 0.9f, MinYL = 15000f, MaxYL = 135000f, MinYP = 0.4f, MaxYP = 0.8f, GTemp = 372.15f, ReqDlc = "", IsGeneric = true },
            new BuiltInGeyserRow { RawId = "slush_salt_water", ElemName = "Brine", Shape = 1, Temp = 263.15f, MinR = 1000f, MaxR = 2000f, MaxP = 500f, MinIL = 60f, MaxIL = 1140f, MinIP = 0.1f, MaxIP = 0.9f, MinYL = 15000f, MaxYL = 135000f, MinYP = 0.4f, MaxYP = 0.8f, GTemp = 263f, ReqDlc = "", IsGeneric = true },
            new BuiltInGeyserRow { RawId = "salt_water", ElemName = "SaltWater", Shape = 1, Temp = 368.15f, MinR = 2000f, MaxR = 4000f, MaxP = 500f, MinIL = 60f, MaxIL = 1140f, MinIP = 0.1f, MaxIP = 0.9f, MinYL = 15000f, MaxYL = 135000f, MinYP = 0.4f, MaxYP = 0.8f, GTemp = 372.15f, ReqDlc = "", IsGeneric = true },
            new BuiltInGeyserRow { RawId = "small_volcano", ElemName = "Magma", Shape = 2, Temp = 2000f, MinR = 400f, MaxR = 800f, MaxP = 150f, MinIL = 6000f, MaxIL = 12000f, MinIP = 0.005f, MaxIP = 0.01f, MinYL = 15000f, MaxYL = 135000f, MinYP = 0.4f, MaxYP = 0.8f, GTemp = 372.15f, ReqDlc = "", IsGeneric = true },
            new BuiltInGeyserRow { RawId = "big_volcano", ElemName = "Magma", Shape = 2, Temp = 2000f, MinR = 800f, MaxR = 1600f, MaxP = 150f, MinIL = 6000f, MaxIL = 12000f, MinIP = 0.005f, MaxIP = 0.01f, MinYL = 15000f, MaxYL = 135000f, MinYP = 0.4f, MaxYP = 0.8f, GTemp = 372.15f, ReqDlc = "", IsGeneric = true },
            new BuiltInGeyserRow { RawId = "liquid_co2", ElemName = "LiquidCarbonDioxide", Shape = 1, Temp = 218f, MinR = 100f, MaxR = 200f, MaxP = 50f, MinIL = 60f, MaxIL = 1140f, MinIP = 0.1f, MaxIP = 0.9f, MinYL = 15000f, MaxYL = 135000f, MinYP = 0.4f, MaxYP = 0.8f, GTemp = 218f, ReqDlc = "", IsGeneric = true },
            new BuiltInGeyserRow { RawId = "hot_co2", ElemName = "CarbonDioxide", Shape = 0, Temp = 773.15f, MinR = 70f, MaxR = 140f, MaxP = 5f, MinIL = 60f, MaxIL = 1140f, MinIP = 0.1f, MaxIP = 0.9f, MinYL = 15000f, MaxYL = 135000f, MinYP = 0.4f, MaxYP = 0.8f, GTemp = 372.15f, ReqDlc = "", IsGeneric = true },
            new BuiltInGeyserRow { RawId = "hot_hydrogen", ElemName = "Hydrogen", Shape = 0, Temp = 773.15f, MinR = 70f, MaxR = 140f, MaxP = 5f, MinIL = 60f, MaxIL = 1140f, MinIP = 0.1f, MaxIP = 0.9f, MinYL = 15000f, MaxYL = 135000f, MinYP = 0.4f, MaxYP = 0.8f, GTemp = 372.15f, ReqDlc = "", IsGeneric = true },
            new BuiltInGeyserRow { RawId = "hot_po2", ElemName = "ContaminatedOxygen", Shape = 0, Temp = 773.15f, MinR = 70f, MaxR = 140f, MaxP = 5f, MinIL = 60f, MaxIL = 1140f, MinIP = 0.1f, MaxIP = 0.9f, MinYL = 15000f, MaxYL = 135000f, MinYP = 0.4f, MaxYP = 0.8f, GTemp = 372.15f, ReqDlc = "", IsGeneric = true },
            new BuiltInGeyserRow { RawId = "slimy_po2", ElemName = "ContaminatedOxygen", Shape = 0, Temp = 333.15f, MinR = 70f, MaxR = 140f, MaxP = 5f, MinIL = 60f, MaxIL = 1140f, MinIP = 0.1f, MaxIP = 0.9f, MinYL = 15000f, MaxYL = 135000f, MinYP = 0.4f, MaxYP = 0.8f, GTemp = 372.15f, ReqDlc = "", IsGeneric = true },
            new BuiltInGeyserRow { RawId = "chlorine_gas", ElemName = "ChlorineGas", Shape = 0, Temp = 333.15f, MinR = 70f, MaxR = 140f, MaxP = 5f, MinIL = 60f, MaxIL = 1140f, MinIP = 0.1f, MaxIP = 0.9f, MinYL = 15000f, MaxYL = 135000f, MinYP = 0.4f, MaxYP = 0.8f, GTemp = 372.15f, ReqDlc = "", IsGeneric = true },
            new BuiltInGeyserRow { RawId = "chlorine_gas_cool", ElemName = "ChlorineGas", Shape = 0, Temp = 278.15f, MinR = 70f, MaxR = 140f, MaxP = 5f, MinIL = 60f, MaxIL = 1140f, MinIP = 0.1f, MaxIP = 0.9f, MinYL = 15000f, MaxYL = 135000f, MinYP = 0.4f, MaxYP = 0.8f, GTemp = 372.15f, ReqDlc = "", IsGeneric = false },
            new BuiltInGeyserRow { RawId = "methane", ElemName = "Methane", Shape = 0, Temp = 423.15f, MinR = 70f, MaxR = 140f, MaxP = 5f, MinIL = 60f, MaxIL = 1140f, MinIP = 0.1f, MaxIP = 0.9f, MinYL = 15000f, MaxYL = 135000f, MinYP = 0.4f, MaxYP = 0.8f, GTemp = 372.15f, ReqDlc = "", IsGeneric = true },
            new BuiltInGeyserRow { RawId = "molten_copper", ElemName = "MoltenCopper", Shape = 2, Temp = 2500f, MinR = 200f, MaxR = 400f, MaxP = 150f, MinIL = 480f, MaxIL = 1080f, MinIP = 0.01666667f, MaxIP = 0.1f, MinYL = 15000f, MaxYL = 135000f, MinYP = 0.4f, MaxYP = 0.8f, GTemp = 372.15f, ReqDlc = "", IsGeneric = true },
            new BuiltInGeyserRow { RawId = "molten_iron", ElemName = "MoltenIron", Shape = 2, Temp = 2800f, MinR = 200f, MaxR = 400f, MaxP = 150f, MinIL = 480f, MaxIL = 1080f, MinIP = 0.01666667f, MaxIP = 0.1f, MinYL = 15000f, MaxYL = 135000f, MinYP = 0.4f, MaxYP = 0.8f, GTemp = 372.15f, ReqDlc = "", IsGeneric = true },
            new BuiltInGeyserRow { RawId = "molten_gold", ElemName = "MoltenGold", Shape = 2, Temp = 2900f, MinR = 200f, MaxR = 400f, MaxP = 150f, MinIL = 480f, MaxIL = 1080f, MinIP = 0.01666667f, MaxIP = 0.1f, MinYL = 15000f, MaxYL = 135000f, MinYP = 0.4f, MaxYP = 0.8f, GTemp = 372.15f, ReqDlc = "", IsGeneric = true },
            new BuiltInGeyserRow { RawId = "molten_aluminum", ElemName = "MoltenAluminum", Shape = 2, Temp = 2000f, MinR = 200f, MaxR = 400f, MaxP = 150f, MinIL = 480f, MaxIL = 1080f, MinIP = 0.01666667f, MaxIP = 0.1f, MinYL = 15000f, MaxYL = 135000f, MinYP = 0.4f, MaxYP = 0.8f, GTemp = 372.15f, ReqDlc = "EXPANSION1_ID", IsGeneric = true },
            new BuiltInGeyserRow { RawId = "molten_tungsten", ElemName = "MoltenTungsten", Shape = 2, Temp = 4000f, MinR = 200f, MaxR = 400f, MaxP = 150f, MinIL = 480f, MaxIL = 1080f, MinIP = 0.01666667f, MaxIP = 0.1f, MinYL = 15000f, MaxYL = 135000f, MinYP = 0.4f, MaxYP = 0.8f, GTemp = 372.15f, ReqDlc = "EXPANSION1_ID", IsGeneric = false },
            new BuiltInGeyserRow { RawId = "molten_niobium", ElemName = "MoltenNiobium", Shape = 2, Temp = 3500f, MinR = 800f, MaxR = 1600f, MaxP = 150f, MinIL = 6000f, MaxIL = 12000f, MinIP = 0.005f, MaxIP = 0.01f, MinYL = 15000f, MaxYL = 135000f, MinYP = 0.4f, MaxYP = 0.8f, GTemp = 372.15f, ReqDlc = "EXPANSION1_ID", IsGeneric = false },
            new BuiltInGeyserRow { RawId = "molten_cobalt", ElemName = "MoltenCobalt", Shape = 2, Temp = 2500f, MinR = 200f, MaxR = 400f, MaxP = 150f, MinIL = 480f, MaxIL = 1080f, MinIP = 0.01666667f, MaxIP = 0.1f, MinYL = 15000f, MaxYL = 135000f, MinYP = 0.4f, MaxYP = 0.8f, GTemp = 372.15f, ReqDlc = "EXPANSION1_ID", IsGeneric = true },
            new BuiltInGeyserRow { RawId = "oil_drip", ElemName = "CrudeOil", Shape = 1, Temp = 600f, MinR = 1f, MaxR = 250f, MaxP = 50f, MinIL = 600f, MaxIL = 600f, MinIP = 1f, MaxIP = 1f, MinYL = 100f, MaxYL = 500f, MinYP = 0.4f, MaxYP = 0.8f, GTemp = 372.15f, ReqDlc = "", IsGeneric = true },
            new BuiltInGeyserRow { RawId = "liquid_sulfur", ElemName = "LiquidSulfur", Shape = 1, Temp = 438.35f, MinR = 1000f, MaxR = 2000f, MaxP = 500f, MinIL = 60f, MaxIL = 1140f, MinIP = 0.1f, MaxIP = 0.9f, MinYL = 15000f, MaxYL = 135000f, MinYP = 0.4f, MaxYP = 0.8f, GTemp = 372.15f, ReqDlc = "EXPANSION1_ID", IsGeneric = true },
            new BuiltInGeyserRow { RawId = "murky_brine", ElemName = "Brine", Shape = 1, Temp = 368.15f, MinR = 2000f, MaxR = 4000f, MaxP = 500f, MinIL = 60f, MaxIL = 1140f, MinIP = 0.1f, MaxIP = 0.9f, MinYL = 15000f, MaxYL = 135000f, MinYP = 0.4f, MaxYP = 0.8f, GTemp = 372.15f, ReqDlc = "DLC5_ID", IsGeneric = false }
        };

        static uint GetFallbackElemRgb(string elemId, int state)
        {
            switch (elemId)
            {
                case "Void": return 0x0E1015u;
                case "Vacuum": return 0x0E1015u;
                case "Oxygen": return 0x7CD0FFu;
                case "ContaminatedOxygen": return 0x7DA864u;
                case "CarbonDioxide": return 0x525763u;
                case "Hydrogen": return 0xE664B4u;
                case "ChlorineGas": return 0x86C94Eu;
                case "Methane": return 0xD8823Bu;
                case "Steam": return 0xC8DCE8u;
                case "SourGas": return 0x75884Cu;
                case "Water": return 0x3A9CF2u;
                case "DirtyWater": return 0x6D7D43u;
                case "SaltWater": return 0x5FB7E8u;
                case "Brine": return 0x88C6D6u;
                case "CrudeOil": return 0x3B2F2Bu;
                case "Petroleum": return 0xB88E28u;
                case "Magma": return 0xF05626u;
                case "LiquidSulfur": return 0xD8BE32u;
                case "SandStone": return 0xB88C54u;
                case "Dirt": return 0x78563Cu;
                case "IgneousRock": return 0x6E5D64u;
                case "Granite": return 0x9C7076u;
                case "Obsidian": return 0x453C4Eu;
                case "Katairite": return 0x56396Bu;
                case "SedimentaryRock": return 0x7B7D6Bu;
                case "MaficRock": return 0x62735Cu;
                case "Algae": return 0x437841u;
                case "SlimeMold": return 0x6D8F3Eu;
                case "Carbon": return 0x35373Eu;
                case "Cuprite": return 0xB8643Du;
                case "IronOre": return 0x6C4E49u;
                case "GoldAmalgam": return 0xD8AF3Au;
                case "Wolframite": return 0x647182u;
                case "AluminumOre": return 0x7D9EB3u;
                case "Cobaltite": return 0x4C79B5u;
                case "Sand": return 0xD2C187u;
                case "Phosphorite": return 0x885C84u;
                case "BleachStone": return 0xB2C994u;
                case "OxyRock": return 0x66B0DCu;
                case "Fertilizer": return 0x8A7152u;
                case "Rust": return 0x9D4D33u;
                case "Salt": return 0xDFE6ECu;
                case "Ice": return 0x90D4F7u;
                case "Snow": return 0xDCEEF8u;
                case "CrushedIce": return 0x7AC0EBu;
                case "BrineIce": return 0x6FAEC9u;
                case "DirtyIce": return 0x698E80u;
                case "SolidCarbonDioxide": return 0xA8B0BAu;
                case "WoodLog": return 0x7B5030u;
                case "Cinnabar": return 0xBA443Au;
                case "NickelOre": return 0x7D8C78u;
                case "Shale": return 0x5C6066u;
                case "Fossil": return 0x8F8A7Cu;
                case "Unobtanium": return 0x261B36u;
            }
            if ((state & 3) == 0) return 0x161920u;
            int h = Math.Abs((elemId ?? "").GetHashCode());
            byte r = (byte)(75 + (h & 0x5F));
            byte g = (byte)(75 + ((h >> 7) & 0x5F));
            byte b = (byte)(85 + ((h >> 14) & 0x5F));
            return (uint)((r << 16) | (g << 8) | b);
        }

        static void LoadHeadlessPo(string gameDir)
        {
            lock (s_poLock)
            {
                if (s_headlessPo != null) return;
                Dictionary<string, string> po = new Dictionary<string, string>(StringComparer.Ordinal);
                try
                {
                    string sa = Path.Combine(gameDir, "OxygenNotIncluded_Data", "StreamingAssets");
                    string zh = Path.Combine(sa, "strings", "strings_preinstalled_zh_klei.po");
                    if (File.Exists(zh))
                    {
                        using (StreamReader sr = new StreamReader(zh, Encoding.UTF8))
                        {
                            string curCtx = null;
                            string line;
                            while ((line = sr.ReadLine()) != null)
                            {
                                if (line.StartsWith("msgctxt \"", StringComparison.Ordinal))
                                {
                                    if (line.Length >= 10) curCtx = line.Substring(9, line.Length - 10);
                                    else curCtx = null;
                                }
                                else if (curCtx != null && line.StartsWith("msgstr \"", StringComparison.Ordinal))
                                {
                                    if (line.Length >= 9)
                                    {
                                        string val = line.Substring(8, line.Length - 9).Replace("\\\"", "\"").Replace("\\n", "\n");
                                        val = CleanRichText(val);
                                        if (val.Length > 0) po[curCtx] = val;
                                    }
                                    curCtx = null;
                                }
                            }
                        }
                    }
                }
                catch { }
                s_headlessPo = po;
            }
        }

        static void PrepopulateDlcManager(string activeDlcCsv)
        {
            Type tDlc = s_asmFp.GetType("DlcManager", true);
            HashSet<string> active = ParseDlcCsv(activeDlcCsv);
            string[] allKnown = { "EXPANSION1_ID", "DLC2_ID", "DLC3_ID", "DLC4_ID", "DLC5_ID", "COSMETIC1_ID", "COSMETIC2_ID" };

            FieldInfo fMain = tDlc.GetField("IsMainThread", ALL);
            if (fMain != null) fMain.SetValue(null, true);

            string[] dictFields = { "dlcSubscribedCache", "dlcPurchasedCache", "dlcAssetsCache" };
            for (int f = 0; f < dictFields.Length; f++)
            {
                FieldInfo fi = tDlc.GetField(dictFields[f], ALL);
                IDictionary dict = fi != null ? (fi.GetValue(null) as IDictionary) : null;
                if (dict == null) continue;
                for (int i = 0; i < allKnown.Length; i++)
                    dict[allKnown[i]] = active.Contains(allKnown[i]);
            }

            // Populate KPlayerPrefs.instance.ints so DlcManager.IsContentSettingEnabled reads enabled state without native PlayerPrefs
            Type tKpp = s_asmFp.GetType("KPlayerPrefs", false);
            if (tKpp != null)
            {
                MethodInfo mGetInst = tKpp.GetMethod("get_instance", ALL);
                object kpp = mGetInst != null ? mGetInst.Invoke(null, null) : null;
                if (kpp == null)
                {
                    kpp = Activator.CreateInstance(tKpp);
                    FieldInfo fInst = tKpp.GetField("_instance", ALL);
                    if (fInst != null) fInst.SetValue(null, kpp);
                }
                if (kpp != null)
                {
                    PropertyInfo pInts = tKpp.GetProperty("ints", ALL);
                    IDictionary ints = pInts != null ? (pInts.GetValue(kpp, null) as IDictionary) : null;
                    if (ints != null)
                    {
                        for (int i = 0; i < allKnown.Length; i++)
                            ints[allKnown[i] + ".ENABLED"] = active.Contains(allKnown[i]) ? 1 : 0;
                    }
                }
            }
        }

        static void SetupHeadlessGlobal()
        {
            try
            {
                Type tGlobal = s_asmCs.GetType("Global", false);
                Type tModMgr = s_asmCs.GetType("KMod.Manager", false);
                if (tGlobal == null || tModMgr == null) return;
                FieldInfo fInst = tGlobal.GetField("<Instance>k__BackingField", ALL);
                if (fInst == null || fInst.GetValue(null) != null) return;

                object g = System.Runtime.Serialization.FormatterServices.GetUninitializedObject(tGlobal);
                object mgr = System.Runtime.Serialization.FormatterServices.GetUninitializedObject(tModMgr);
                FieldInfo fMods = tModMgr.GetField("mods", ALL);
                if (fMods != null && fMods.GetValue(mgr) == null)
                    fMods.SetValue(mgr, Activator.CreateInstance(fMods.FieldType));
                FieldInfo fModMgr = tGlobal.GetField("modManager", ALL);
                if (fModMgr != null) fModMgr.SetValue(g, mgr);
                fInst.SetValue(null, g);
            }
            catch { }
        }

        static bool InitHeadlessWorldGen(string gameDir, string activeDlcCsv, string catalogPath, out string err)
        {
            err = null;
            try
            {
                LoadHeadlessPo(gameDir);
                PrepopulateDlcManager(activeDlcCsv);
                SetupHeadlessGlobal();

                // Initialize Klei.FileSystem once
                Type tFs = s_asmFp.GetType("Klei.FileSystem", true);
                FieldInfo fSources = tFs.GetField("file_sources", ALL);
                IList sources = fSources != null ? (fSources.GetValue(null) as IList) : null;
                if (sources == null || sources.Count == 0)
                {
                    MethodInfo mFsInit = tFs.GetMethod("Initialize", ALL);
                    if (mFsInit != null) mFsInit.Invoke(null, null);
                }

                // Clear & reload SettingsCache strictly for the requested DLCs
                MethodInfo mScClear = s_tSettingsCache.GetMethod("Clear", ALL);
                if (mScClear != null)
                {
                    try { mScClear.Invoke(null, null); } catch { }
                }

                Type tYamlErr = s_asmFp.GetType("Klei.YamlIO+Error", false) ?? s_asmFp.GetType("YamlIO+Error", false);
                object errList = tYamlErr != null ? Activator.CreateInstance(typeof(List<>).MakeGenericType(tYamlErr)) : null;
                MethodInfo mLoadFiles = null;
                MethodInfo[] scMethods = s_tSettingsCache.GetMethods(ALL);
                for (int i = 0; i < scMethods.Length; i++)
                {
                    if (scMethods[i].Name == "LoadFiles" && scMethods[i].GetParameters().Length == 1)
                    {
                        mLoadFiles = scMethods[i];
                        break;
                    }
                }
                if (mLoadFiles == null) { err = "no-sc-loadfiles"; return false; }
                mLoadFiles.Invoke(null, new object[] { errList });

                bool tcInitted = false;
                if (s_pTcInitted != null) tcInitted = (bool)s_pTcInitted.GetValue(null, null);
                else if (s_fTcInitted != null) tcInitted = (bool)s_fTcInitted.GetValue(null);
                if (!tcInitted && s_mTcInit != null)
                    s_mTcInit.Invoke(null, null);

                // Load optional catalog override / live game colors exported by GETWORKERDATA
                Dictionary<int, uint> liveElemColors = new Dictionary<int, uint>();
                Dictionary<int, string> liveElemNames = new Dictionary<int, string>();
                List<string[]> liveGeyserRows = new List<string[]>();
                if (!string.IsNullOrEmpty(catalogPath) && File.Exists(catalogPath))
                {
                    try
                    {
                        string[] clines = File.ReadAllLines(catalogPath, Encoding.UTF8);
                        for (int i = 0; i < clines.Length; i++)
                        {
                            string cl = clines[i];
                            if (string.IsNullOrEmpty(cl)) continue;
                            string[] tp = cl.Split('\t');
                            if (tp[0] == "E" && tp.Length >= 7)
                            {
                                int eh, r, g, b;
                                if (int.TryParse(tp[1], out eh) && int.TryParse(tp[3], out r) && int.TryParse(tp[4], out g) && int.TryParse(tp[5], out b))
                                {
                                    liveElemColors[eh] = (uint)(((r & 0xFF) << 16) | ((g & 0xFF) << 8) | (b & 0xFF));
                                    if (!string.IsNullOrEmpty(tp[6])) liveElemNames[eh] = tp[6];
                                }
                            }
                            else if (tp[0] == "G" && tp.Length >= 22)
                            {
                                liveGeyserRows.Add(tp);
                            }
                        }
                    }
                    catch { }
                }

                InitHeadlessElements(liveElemColors, liveElemNames);
                InitHeadlessGeysers(activeDlcCsv, liveGeyserRows);

                if (s_fWgVoidElem.GetValue(null) == null && s_mWgSetupDefaultElems != null)
                    s_mWgSetupDefaultElems.Invoke(null, null);

                IList chkEl = s_fElements != null ? (s_fElements.GetValue(null) as IList) : null;
                FieldInfo fVac = s_tWorldGen.GetField("vacuumElement", ALL);
                if (chkEl == null || chkEl.Count == 0 || (fVac != null && fVac.GetValue(null) == null))
                {
                    err = string.Format("elems={0} void={1} vac={2}",
                        chkEl != null ? chkEl.Count : -1,
                        s_fWgVoidElem.GetValue(null) != null ? 1 : 0,
                        (fVac != null && fVac.GetValue(null) != null) ? 1 : 0);
                    return false;
                }

                return true;
            }
            catch (Exception e)
            {
                Exception inner = e;
                while (inner.InnerException != null) inner = inner.InnerException;
                string st = ((inner.StackTrace ?? "") + " || OUTER: " + (e.StackTrace ?? "")).Replace('\r', ' ').Replace('\n', ' ');
                if (st.Length > 1400) st = st.Substring(0, 1400);
                err = inner.GetType().Name + ":" + inner.Message + " | " + st;
                return false;
            }
        }

        static void InitHeadlessElements(Dictionary<int, uint> liveColors, Dictionary<int, string> liveNames)
        {
            IList curElems = s_fElements != null ? (s_fElements.GetValue(null) as IList) : null;
            if (curElems != null && curElems.Count > 10) return;

            Type tElem = s_asmCs.GetType("Element", true);
            Type tSubst = s_asmCs.GetType("Substance", true);
            Type tCol32 = s_asmCore.GetType("UnityEngine.Color32", true);
            Type tDlcMgr = s_asmFp.GetType("DlcManager", true);
            Type tTagMgr = s_asmFp.GetType("TagManager", true);
            MethodInfo mTagCreate2 = tTagMgr.GetMethod("Create", ALL, null, new Type[] { typeof(string), typeof(string) }, null);
            MethodInfo mIsSub = tDlcMgr.GetMethod("IsContentSubscribed", ALL, null, new Type[] { typeof(string) }, null);
            MethodInfo mCollect = s_tElementLoader.GetMethod("CollectElementsFromYAML", ALL, null, Type.EmptyTypes, null);
            MethodInfo mCopy = s_tElementLoader.GetMethod("CopyEntryToElement", ALL);
            MethodInfo mFinal = s_tElementLoader.GetMethod("FinaliseElementsTable", ALL);
            FieldInfo fElemTable = s_tElementLoader.GetField("elementTable", ALL);
            FieldInfo fElemTagTable = s_tElementLoader.GetField("elementTagTable", ALL);

            IList entries = mCollect != null ? (mCollect.Invoke(null, null) as IList) : null;
            if (entries != null && entries.Count > 0)
            {
                IList elemsList = s_fElements.GetValue(null) as IList;
                if (elemsList == null)
                {
                    elemsList = (IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(tElem));
                    s_fElements.SetValue(null, elemsList);
                }
                IDictionary elemTable = fElemTable != null ? (fElemTable.GetValue(null) as IDictionary) : null;
                if (elemTable == null && fElemTable != null)
                {
                    elemTable = (IDictionary)Activator.CreateInstance(fElemTable.FieldType);
                    fElemTable.SetValue(null, elemTable);
                }
                IDictionary tagTable = fElemTagTable != null ? (fElemTagTable.GetValue(null) as IDictionary) : null;
                if (tagTable == null && fElemTagTable != null)
                {
                    tagTable = (IDictionary)Activator.CreateInstance(fElemTagTable.FieldType);
                    fElemTagTable.SetValue(null, tagTable);
                }
                elemsList.Clear();
                if (elemTable != null) elemTable.Clear();
                if (tagTable != null) tagTable.Clear();

                Type tEntry = entries[0].GetType();
                FieldInfo fEntId = tEntry.GetField("<elementId>k__BackingField", ALL);
                FieldInfo fEntDlc = tEntry.GetField("<dlcId>k__BackingField", ALL);
                FieldInfo fEntLoc = tEntry.GetField("<localizationID>k__BackingField", ALL);
                FieldInfo fEntState = tEntry.GetField("<state>k__BackingField", ALL);

                FieldInfo fElId = tElem.GetField("id", ALL);
                FieldInfo fElTag = tElem.GetField("tag", ALL);
                FieldInfo fElName = tElem.GetField("<name>k__BackingField", ALL);
                FieldInfo fElNameUpper = tElem.GetField("<nameUpperCase>k__BackingField", ALL);
                FieldInfo fElSubst = tElem.GetField("substance", ALL);

                FieldInfo fSubElemId = tSubst.GetField("elementID", ALL);
                FieldInfo fSubName = tSubst.GetField("name", ALL);
                FieldInfo fSubNameTag = tSubst.GetField("nameTag", ALL);
                FieldInfo fSubUiCol = tSubst.GetField("uiColour", ALL);
                FieldInfo fSubCol = tSubst.GetField("colour", ALL);
                ConstructorInfo cCol32 = tCol32.GetConstructor(new Type[] { typeof(byte), typeof(byte), typeof(byte), typeof(byte) });

                Hashtable subTable = new Hashtable();
                Type tHash = s_asmFp.GetType("Hash", true);
                MethodInfo mSdbm = tHash.GetMethod("SDBMLower", ALL, null, new Type[] { typeof(string) }, null);

                for (int i = 0; i < entries.Count; i++)
                {
                    object ent = entries[i];
                    if (ent == null) continue;
                    string dlcId = fEntDlc != null ? (fEntDlc.GetValue(ent) as string) : null;
                    if (!string.IsNullOrEmpty(dlcId) && mIsSub != null && !(bool)mIsSub.Invoke(null, new object[] { dlcId }))
                        continue;

                    object idEnum = fEntId.GetValue(ent);
                    string idStr = idEnum != null ? idEnum.ToString() : "";
                    int idInt = (idEnum is string || !(idEnum is Enum || idEnum is IConvertible))
                        ? (int)mSdbm.Invoke(null, new object[] { idStr })
                        : Convert.ToInt32(idEnum);
                    if (elemTable != null && elemTable.Contains(idInt)) continue;

                    string locKey = fEntLoc != null ? (fEntLoc.GetValue(ent) as string) : null;
                    string disp = null;
                    if (!liveNames.TryGetValue(idInt, out disp) || string.IsNullOrEmpty(disp))
                        disp = TryGetString(locKey);
                    if (string.IsNullOrEmpty(disp))
                        disp = TryGetString("STRINGS.ELEMENTS." + idStr.ToUpperInvariant() + ".NAME");
                    if (string.IsNullOrEmpty(disp)) disp = idStr;
                    disp = CleanRichText(disp);

                    object stObj = fEntState != null ? fEntState.GetValue(ent) : null;
                    int stVal = 0;
                    if (stObj is Enum || stObj is int) stVal = Convert.ToInt32(stObj);
                    else if (stObj is string && string.Equals((string)stObj, "Gas", StringComparison.OrdinalIgnoreCase)) stVal = 0;
                    else stVal = 3;
                    uint rgb;
                    if (!liveColors.TryGetValue(idInt, out rgb))
                        rgb = GetFallbackElemRgb(idStr, stVal);
                    object col32 = cCol32.Invoke(new object[] { (byte)((rgb >> 16) & 0xFF), (byte)((rgb >> 8) & 0xFF), (byte)(rgb & 0xFF), (byte)255 });

                    object finalIdObj = Enum.ToObject(fElId.FieldType, idInt);
                    object tagObj = mTagCreate2 != null ? mTagCreate2.Invoke(null, new object[] { idStr, disp }) : null;

                    object sub = Activator.CreateInstance(tSubst);
                    if (fSubElemId != null) fSubElemId.SetValue(sub, finalIdObj);
                    if (fSubName != null) fSubName.SetValue(sub, disp);
                    if (fSubNameTag != null && tagObj != null) fSubNameTag.SetValue(sub, tagObj);
                    if (fSubUiCol != null) fSubUiCol.SetValue(sub, col32);
                    if (fSubCol != null) fSubCol.SetValue(sub, col32);

                    object el = Activator.CreateInstance(tElem);
                    fElId.SetValue(el, finalIdObj);
                    if (fElTag != null && tagObj != null) fElTag.SetValue(el, tagObj);
                    if (fElName != null) fElName.SetValue(el, disp);
                    if (fElNameUpper != null) fElNameUpper.SetValue(el, disp.ToUpperInvariant());
                    if (fElSubst != null) fElSubst.SetValue(el, sub);

                    mCopy.Invoke(null, new object[] { ent, el });

                    elemsList.Add(el);
                    if (elemTable != null) elemTable[idInt] = el;
                    if (tagTable != null && fElTag != null) tagTable[fElTag.GetValue(el)] = el;
                    subTable[finalIdObj] = sub;
                }

                if (mFinal != null)
                {
                    ParameterInfo[] fp = mFinal.GetParameters();
                    if (fp.Length == 1) mFinal.Invoke(null, new object[] { subTable });
                    else mFinal.Invoke(null, null);
                }
            }
        }

        static void InitHeadlessGeysers(string activeDlcCsv, List<string[]> liveRows)
        {
            if (s_tGeyserCfg == null || s_tGeyserType == null || s_fGcTypesList == null) return;
            Type tListGt = typeof(List<>).MakeGenericType(s_tGeyserType);
            IList gList = s_fGcTypesList.GetValue(null) as IList;
            if (gList == null)
            {
                gList = (IList)Activator.CreateInstance(tListGt);
                s_fGcTypesList.SetValue(null, gList);
            }
            else
            {
                gList.Clear();
            }

            Type tSimHashes = s_asmCs.GetType("SimHashes", true);
            Type tShape = s_asmCs.GetType("GeyserConfigurator+GeyserShape", true);
            ConstructorInfo cGt18 = s_tGeyserType.GetConstructor(ALL, null, new Type[]
            {
                typeof(string), tSimHashes, tShape, typeof(float), typeof(float), typeof(float), typeof(float),
                typeof(string[]), typeof(string[]),
                typeof(float), typeof(float), typeof(float), typeof(float),
                typeof(float), typeof(float), typeof(float), typeof(float), typeof(float)
            }, null);
            if (cGt18 == null) return;

            List<GeyserPoolEntry> genericPool = new List<GeyserPoolEntry>();
            Dictionary<string, GeyserPoolEntry> allByPrefab = new Dictionary<string, GeyserPoolEntry>(StringComparer.OrdinalIgnoreCase);
            Dictionary<string, GeyserPoolEntry> allByRaw = new Dictionary<string, GeyserPoolEntry>(StringComparer.OrdinalIgnoreCase);
            HashSet<string> activeDlcs = ParseDlcCsv(activeDlcCsv);

            if (liveRows != null && liveRows.Count > 0)
            {
                for (int i = 0; i < liveRows.Count; i++)
                {
                    string[] tp = liveRows[i];
                    string prefabId = tp[1];
                    string rawId = tp[2];
                    int elemHash = int.Parse(tp[3], CultureInfo.InvariantCulture);
                    int shapeVal = int.Parse(tp[4], CultureInfo.InvariantCulture);
                    float temp = float.Parse(tp[5], CultureInfo.InvariantCulture);
                    float minR = float.Parse(tp[6], CultureInfo.InvariantCulture);
                    float maxR = float.Parse(tp[7], CultureInfo.InvariantCulture);
                    float maxP = float.Parse(tp[8], CultureInfo.InvariantCulture);
                    float minIL = float.Parse(tp[9], CultureInfo.InvariantCulture);
                    float maxIL = float.Parse(tp[10], CultureInfo.InvariantCulture);
                    float minIP = float.Parse(tp[11], CultureInfo.InvariantCulture);
                    float maxIP = float.Parse(tp[12], CultureInfo.InvariantCulture);
                    float minYL = float.Parse(tp[13], CultureInfo.InvariantCulture);
                    float maxYL = float.Parse(tp[14], CultureInfo.InvariantCulture);
                    float minYP = float.Parse(tp[15], CultureInfo.InvariantCulture);
                    float maxYP = float.Parse(tp[16], CultureInfo.InvariantCulture);
                    float gTemp = float.Parse(tp[17], CultureInfo.InvariantCulture);
                    string[] reqDlc = string.IsNullOrEmpty(tp[18]) ? null : tp[18].Split(',');
                    string[] forbDlc = string.IsNullOrEmpty(tp[19]) ? null : tp[19].Split(',');
                    bool isGeneric = tp[20] == "1";
                    string locName = tp[21];

                    object gt = cGt18.Invoke(new object[]
                    {
                        rawId, Enum.ToObject(tSimHashes, elemHash), Enum.ToObject(tShape, shapeVal),
                        temp, minR, maxR, maxP, reqDlc, forbDlc,
                        minIL, maxIL, minIP, maxIP, minYL, maxYL, minYP, maxYP, gTemp
                    });
                    if (string.IsNullOrEmpty(locName))
                        locName = CleanRichText(TryGetString("STRINGS.CREATURES.SPECIES.GEYSER." + rawId.ToUpperInvariant() + ".NAME") ?? "");

                    RegisterHeadlessGeyserEntry(prefabId, rawId, gt, locName, reqDlc, forbDlc, isGeneric, activeDlcs,
                        gList, genericPool, allByPrefab, allByRaw);
                }
            }
            else
            {
                for (int i = 0; i < s_builtInGeysers.Length; i++)
                {
                    BuiltInGeyserRow r = s_builtInGeysers[i];
                    object elemEnum = Enum.Parse(tSimHashes, r.ElemName, true);
                    object shapeEnum = Enum.ToObject(tShape, r.Shape);
                    string[] reqDlc = string.IsNullOrEmpty(r.ReqDlc) ? null : new string[] { r.ReqDlc };
                    object gt = cGt18.Invoke(new object[]
                    {
                        r.RawId, elemEnum, shapeEnum,
                        r.Temp, r.MinR, r.MaxR, r.MaxP, reqDlc, null,
                        r.MinIL, r.MaxIL, r.MinIP, r.MaxIP, r.MinYL, r.MaxYL, r.MinYP, r.MaxYP, r.GTemp
                    });
                    string prefabId = "GeyserGeneric_" + r.RawId;
                    string locName = CleanRichText(TryGetString("STRINGS.CREATURES.SPECIES.GEYSER." + r.RawId.ToUpperInvariant() + ".NAME") ?? "");
                    RegisterHeadlessGeyserEntry(prefabId, r.RawId, gt, locName, reqDlc, null, r.IsGeneric, activeDlcs,
                        gList, genericPool, allByPrefab, allByRaw);
                }
            }

            s_geyserPoolCache[activeDlcCsv ?? ""] = new CachedGeyserPool
            {
                GenericPool = genericPool,
                AllByPrefab = allByPrefab,
                AllByRaw = allByRaw
            };
        }

        static void RegisterHeadlessGeyserEntry(
            string prefabId,
            string rawId,
            object gt,
            string locName,
            string[] reqDlc,
            string[] forbDlc,
            bool isGeneric,
            HashSet<string> activeDlcs,
            IList gList,
            List<GeyserPoolEntry> genericPool,
            Dictionary<string, GeyserPoolEntry> allByPrefab,
            Dictionary<string, GeyserPoolEntry> allByRaw)
        {
            GeyserPoolEntry entry = new GeyserPoolEntry
            {
                PrefabId = prefabId,
                RawId = rawId,
                LocalizedName = !string.IsNullOrEmpty(locName) ? locName : null,
                GeyserTypeObj = gt
            };
            allByPrefab[prefabId] = entry;
            allByRaw[rawId] = entry;

            // GeyserGenericConfig.GenerateConfigs() calls RemoveAll on disabled DLC entries
            bool ok = true;
            if (activeDlcs != null && activeDlcs.Count > 0)
            {
                if (reqDlc != null)
                    for (int k = 0; k < reqDlc.Length; k++)
                        if (!string.IsNullOrEmpty(reqDlc[k]) && !activeDlcs.Contains(reqDlc[k])) { ok = false; break; }
                if (ok && forbDlc != null)
                    for (int k = 0; k < forbDlc.Length; k++)
                        if (!string.IsNullOrEmpty(forbDlc[k]) && activeDlcs.Contains(forbDlc[k])) { ok = false; break; }
            }
            if (!ok) return;

            gList.Add(gt);
            if (isGeneric) genericPool.Add(entry);
        }

        public static int RunHeadlessWorker(string gameDir)
        {
            try
            {
                s_isHeadlessWorker = true;
                s_headlessGameDir = gameDir ?? "";
                Thread.CurrentThread.CurrentCulture = CultureInfo.InvariantCulture;
                Console.InputEncoding = Encoding.UTF8;
                Console.OutputEncoding = Encoding.UTF8;

                string managedDir = Path.Combine(s_headlessGameDir, "OxygenNotIncluded_Data", "Managed");
                AppDomain.CurrentDomain.AssemblyResolve += (s, e) =>
                {
                    try
                    {
                        string name = new AssemblyName(e.Name).Name + ".dll";
                        string cand = Path.Combine(managedDir, name);
                        if (File.Exists(cand)) return Assembly.LoadFrom(cand);
                    }
                    catch { }
                    return null;
                };

                s_asmCore = Assembly.LoadFrom(Path.Combine(managedDir, "UnityEngine.CoreModule.dll"));
                s_asmFp = Assembly.LoadFrom(Path.Combine(managedDir, "Assembly-CSharp-firstpass.dll"));
                s_asmCs = Assembly.LoadFrom(Path.Combine(managedDir, "Assembly-CSharp.dll"));

                string initErr;
                if (!InitReflection(out initErr))
                {
                    Console.Error.WriteLine("ERR reflect:" + initErr);
                    return 10;
                }

                if (s_fKcrIgnoreAll != null && s_fKcrIgnoreAll.IsStatic)
                    try { s_fKcrIgnoreAll.SetValue(null, true); } catch { }
                if (s_fDebugLoggingDisabled != null && s_fDebugLoggingDisabled.IsStatic)
                    try { s_fDebugLoggingDisabled.SetValue(null, true); } catch { }

                Console.WriteLine("READY");
                Console.Out.Flush();

                string line;
                while ((line = Console.ReadLine()) != null)
                {
                    line = line.Trim();
                    if (line.Length == 0) continue;
                    if (string.Equals(line, "QUIT", StringComparison.OrdinalIgnoreCase))
                        break;

                    string resp;
                    try
                    {
                        if (line.StartsWith("INIT ", StringComparison.OrdinalIgnoreCase))
                        {
                            string rest = line.Substring(5);
                            int bar = rest.IndexOf('|');
                            string dlcCsv = bar >= 0 ? rest.Substring(0, bar).Trim() : rest.Trim();
                            string catPath = bar >= 0 ? rest.Substring(bar + 1).Trim() : "";
                            string iErr;
                            resp = InitHeadlessWorldGen(s_headlessGameDir, dlcCsv, catPath, out iErr)
                                ? "OK init"
                                : ("ERR init:" + iErr);
                        }
                        else if (line.StartsWith("BATCH ", StringComparison.OrdinalIgnoreCase))
                        {
                            string[] ps = line.Substring(6).Split('|');
                            if (ps.Length < 6) resp = "ERR bad-batch-args";
                            else
                            {
                                string recOut = ps.Length > 6 ? ps[6].Trim() : "";
                                resp = RunBatchPoi(ps[0].Trim(), ps[1].Trim(), ps[2].Trim(), ps[3].Trim(), "", ps[4].Trim(), ps[5].Trim(), recOut);
                            }
                        }
                        else if (line.StartsWith("MINE ", StringComparison.OrdinalIgnoreCase))
                        {
                            string[] ps = line.Substring(5).Split('|');
                            if (ps.Length < 6) resp = "ERR bad-mine-args";
                            else
                                resp = RunMineBatch(ps[0].Trim(), ps[1].Trim(), ps[2].Trim(), ps[3].Trim(), ps[4].Trim(), ps[5].Trim());
                        }
                        else if (line.StartsWith("FAST ", StringComparison.OrdinalIgnoreCase))
                        {
                            string[] ps = line.Substring(5).Split('|');
                            if (ps.Length < 6) resp = "ERR bad-fast-args";
                            else resp = GeneratePreview(ps[0].Trim() + "|" + ps[1].Trim() + "|" + ps[2].Trim() + "|" + ps[3].Trim() + "|" + ps[4].Trim() + "|" + ps[5].Trim() + "||FASTPOI");
                        }
                        else if (line.StartsWith("STARMAP ", StringComparison.OrdinalIgnoreCase))
                        {
                            string[] ps = line.Substring(8).Split('|');
                            if (ps.Length < 6) resp = "ERR bad-starmap-args";
                            else resp = GenerateStarmap(string.Join("|", ps));
                        }
                        else if (line.StartsWith("PREVIEW ", StringComparison.OrdinalIgnoreCase))
                        {
                            string[] ps = line.Substring(8).Split('|');
                            if (ps.Length < 6) resp = "ERR bad-prev-args";
                            else resp = GeneratePreview(ps[0].Trim() + "|" + ps[1].Trim() + "|" + ps[2].Trim() + "|" + ps[3].Trim() + "|" + ps[4].Trim() + "|" + ps[5].Trim() + "|");
                        }
                        else
                        {
                            resp = "ERR unknown-worker-cmd";
                        }
                    }
                    catch (Exception ex)
                    {
                        Exception inner = ex;
                        while (inner.InnerException != null) inner = inner.InnerException;
                        resp = "ERR worker-exc:" + SanitizeSingleLine(inner.Message);
                    }

                    Console.WriteLine(resp);
                    Console.Out.Flush();
                }

                return 0;
            }
            catch (Exception e)
            {
                Exception inner = e;
                while (inner.InnerException != null) inner = inner.InnerException;
                Console.Error.WriteLine("FATAL: " + inner.GetType().Name + ": " + inner.Message);
                return 11;
            }
        }

        // ==================== Mod 管理器与 Steam 更新（双运行时纯反射） ====================

        static object GetKModManager()
        {
            try
            {
                string _eaErr;
                if (s_asmCs == null) InitAssemblies(out _eaErr);
                if (s_asmCs == null) return null;
                Type tGlobal = s_asmCs.GetType("Global", false);
                if (tGlobal == null) return null;
                PropertyInfo pInst = tGlobal.GetProperty("Instance", ALL);
                FieldInfo fInst = tGlobal.GetField("Instance", ALL);
                object g = pInst != null ? pInst.GetValue(null, null) : (fInst != null ? fInst.GetValue(null) : null);
                if (g == null) return null;
                FieldInfo fMgr = tGlobal.GetField("modManager", ALL);
                if (fMgr != null) return fMgr.GetValue(g);
                PropertyInfo pMgr = tGlobal.GetProperty("modManager", ALL);
                return pMgr != null ? pMgr.GetValue(g, null) : null;
            }
            catch { return null; }
        }

        static string GetKModsDirectory()
        {
            try
            {
                string _eaErr;
                if (s_asmCs == null) InitAssemblies(out _eaErr);
                Type tMgr = s_asmCs != null ? s_asmCs.GetType("KMod.Manager", false) : null;
                if (tMgr != null)
                {
                    MethodInfo mDir = tMgr.GetMethod("GetDirectory", ALL, null, Type.EmptyTypes, null);
                    if (mDir != null)
                    {
                        string d = mDir.Invoke(null, null) as string;
                        if (!string.IsNullOrEmpty(d)) return d;
                    }
                }
            }
            catch { }
            return "";
        }

        static bool IsSelfTrainerMod(string id, string staticId)
        {
            return string.Equals(staticId, "ONITrainerMod", StringComparison.OrdinalIgnoreCase)
                || string.Equals(id, "3858103753", StringComparison.OrdinalIgnoreCase)
                || string.Equals(id, "ONITrainer", StringComparison.OrdinalIgnoreCase);
        }

        static void ResolveSteamUgcApi(out Type tSteamUgc, out ConstructorInfo cPubId, out MethodInfo mGetState, out MethodInfo mGetInstall, out MethodInfo mDownload)
        {
            tSteamUgc = null;
            cPubId = null;
            mGetState = null;
            mGetInstall = null;
            mDownload = null;
            try
            {
                Assembly[] asms = AppDomain.CurrentDomain.GetAssemblies();
                Type tPubId = null;
                for (int i = 0; i < asms.Length; i++)
                {
                    if (tSteamUgc == null) tSteamUgc = asms[i].GetType("Steamworks.SteamUGC", false);
                    if (tPubId == null) tPubId = asms[i].GetType("Steamworks.PublishedFileId_t", false);
                    if (tSteamUgc != null && tPubId != null) break;
                }
                if (tSteamUgc == null || tPubId == null) return;
                cPubId = tPubId.GetConstructor(new Type[] { typeof(ulong) });
                mGetState = tSteamUgc.GetMethod("GetItemState", ALL, null, new Type[] { tPubId }, null);
                mDownload = tSteamUgc.GetMethod("DownloadItem", ALL, null, new Type[] { tPubId, typeof(bool) }, null);
                MethodInfo[] ms = tSteamUgc.GetMethods(ALL);
                for (int i = 0; i < ms.Length; i++)
                {
                    if (ms[i].Name == "GetItemInstallInfo" && ms[i].GetParameters().Length == 5)
                    {
                        mGetInstall = ms[i];
                        break;
                    }
                }
            }
            catch { }
        }

        static string CmdModList()
        {
            object mgr = GetKModManager();
            if (mgr == null) return "ERR no-mod-manager";
            Type tMgr = mgr.GetType();
            FieldInfo fMods = tMgr.GetField("mods", ALL);
            FieldInfo fDirty = tMgr.GetField("dirty", ALL);
            IList mods = fMods != null ? (fMods.GetValue(mgr) as IList) : null;
            if (mods == null) return "ERR no-mods-list";
            bool dirty = false;
            try { if (fDirty != null) dirty = Convert.ToBoolean(fDirty.GetValue(mgr), CultureInfo.InvariantCulture); } catch { }

            Type tSteamUgc; ConstructorInfo cPubId; MethodInfo mGetState, mGetInstall, mDownload;
            ResolveSteamUgcApi(out tSteamUgc, out cPubId, out mGetState, out mGetInstall, out mDownload);
            bool steamReady = (tSteamUgc != null && cPubId != null && mGetState != null);

            StringBuilder sb = new StringBuilder(4096);
            sb.Append("OK dirty:").Append(dirty ? "1" : "0")
              .Append("|steamReady:").Append(steamReady ? "1" : "0")
              .Append("|dir:").Append(GetKModsDirectory().Replace('|', '/'));

            for (int i = 0; i < mods.Count; i++)
            {
                object mod = mods[i];
                if (mod == null) continue;
                Type tm = mod.GetType();
                FieldInfo fLabel = tm.GetField("label", ALL);
                object label = fLabel != null ? fLabel.GetValue(mod) : null;
                if (label == null) continue;
                Type tl = label.GetType();

                FieldInfo fPlat = tl.GetField("distribution_platform", ALL);
                FieldInfo fId = tl.GetField("id", ALL);
                FieldInfo fTitle = tl.GetField("title", ALL);
                FieldInfo fVer = tl.GetField("version", ALL);
                PropertyInfo pPath = tl.GetProperty("install_path", ALL);

                string plat = fPlat != null ? (fPlat.GetValue(label) != null ? fPlat.GetValue(label).ToString() : "Local") : "Local";
                string id = fId != null ? (fId.GetValue(label) as string ?? "") : "";
                string title = fTitle != null ? (fTitle.GetValue(label) as string ?? id) : id;
                long instTs = 0;
                try { if (fVer != null) instTs = Convert.ToInt64(fVer.GetValue(label), CultureInfo.InvariantCulture); } catch { }
                string installPath = "";
                try { if (pPath != null) installPath = pPath.GetValue(label, null) as string ?? ""; } catch { }

                PropertyInfo pStatic = tm.GetProperty("staticID", ALL);
                FieldInfo fStatic = tm.GetField("<staticID>k__BackingField", ALL);
                string staticId = pStatic != null ? (pStatic.GetValue(mod, null) as string ?? "") : (fStatic != null ? (fStatic.GetValue(mod) as string ?? "") : "");

                bool enabled = false;
                try
                {
                    MethodInfo mIsEn = tm.GetMethod("IsEnabledForActiveDlc", ALL, null, Type.EmptyTypes, null);
                    if (mIsEn != null) enabled = (bool)mIsEn.Invoke(mod, null);
                    else
                    {
                        FieldInfo fEn = tm.GetField("enabled", ALL);
                        if (fEn != null) enabled = Convert.ToBoolean(fEn.GetValue(mod), CultureInfo.InvariantCulture);
                    }
                }
                catch { }
                bool active = false;
                try
                {
                    MethodInfo mAct = tm.GetMethod("IsActive", ALL, null, Type.EmptyTypes, null);
                    if (mAct != null) active = (bool)mAct.Invoke(mod, null);
                }
                catch { }

                string status = "ok";
                try
                {
                    FieldInfo fSt = tm.GetField("status", ALL);
                    if (fSt != null && fSt.GetValue(mod) != null) status = fSt.GetValue(mod).ToString();
                }
                catch { }
                string compat = "OK";
                try
                {
                    FieldInfo fCp = tm.GetField("contentCompatability", ALL);
                    if (fCp != null && fCp.GetValue(mod) != null) compat = fCp.GetValue(mod).ToString();
                }
                catch { }
                int crashes = 0;
                try
                {
                    FieldInfo fCr = tm.GetField("crash_count", ALL);
                    if (fCr != null) crashes = Convert.ToInt32(fCr.GetValue(mod), CultureInfo.InvariantCulture);
                }
                catch { }
                string verStr = "";
                try
                {
                    FieldInfo fPmi = tm.GetField("packagedModInfo", ALL);
                    object pmi = fPmi != null ? fPmi.GetValue(mod) : null;
                    if (pmi != null)
                    {
                        PropertyInfo pv = pmi.GetType().GetProperty("version", ALL);
                        if (pv != null) verStr = pv.GetValue(pmi, null) as string ?? "";
                    }
                }
                catch { }

                long steamTs = 0;
                string updState = string.Equals(plat, "Steam", StringComparison.OrdinalIgnoreCase) ? "ok" : "local";
                ulong pubIdVal;
                if (steamReady && string.Equals(plat, "Steam", StringComparison.OrdinalIgnoreCase) && ulong.TryParse(id, NumberStyles.Integer, CultureInfo.InvariantCulture, out pubIdVal))
                {
                    try
                    {
                        object pubId = cPubId.Invoke(new object[] { pubIdVal });
                        uint itemState = Convert.ToUInt32(mGetState.Invoke(null, new object[] { pubId }), CultureInfo.InvariantCulture);
                        if ((itemState & 48u) != 0u) updState = "downloading";
                        else if ((itemState & 8u) != 0u) updState = "outdated";

                        if (mGetInstall != null)
                        {
                            object[] args = new object[] { pubId, (ulong)0, "", (uint)1024, (uint)0 };
                            bool ok = (bool)mGetInstall.Invoke(null, args);
                            if (ok) steamTs = Convert.ToInt64(args[4], CultureInfo.InvariantCulture);
                        }
                        if (updState == "ok" && steamTs > 0 && instTs > 1000000000L && steamTs > instTs)
                            updState = "outdated";
                    }
                    catch { }
                }

                title = title.Replace('\t', ' ').Replace('\r', ' ').Replace('\n', ' ');
                installPath = installPath.Replace('\t', ' ').Replace('\r', ' ').Replace('\n', ' ');
                verStr = verStr.Replace('\t', ' ').Replace('\r', ' ').Replace('\n', ' ');

                sb.Append('\n')
                  .Append(i.ToString(CultureInfo.InvariantCulture)).Append('\t')
                  .Append(plat).Append('\t')
                  .Append(id).Append('\t')
                  .Append(staticId).Append('\t')
                  .Append(enabled ? "1" : "0").Append('\t')
                  .Append(active ? "1" : "0").Append('\t')
                  .Append(status).Append('\t')
                  .Append(compat).Append('\t')
                  .Append(crashes.ToString(CultureInfo.InvariantCulture)).Append('\t')
                  .Append(verStr).Append('\t')
                  .Append(instTs.ToString(CultureInfo.InvariantCulture)).Append('\t')
                  .Append(steamTs.ToString(CultureInfo.InvariantCulture)).Append('\t')
                  .Append(updState).Append('\t')
                  .Append(installPath).Append('\t')
                  .Append(title);
            }
            return sb.ToString();
        }

        static void SetModEnabledHelper(object mgr, object mod, object label, bool enable)
        {
            Type tMgr = mgr.GetType();
            MethodInfo mEn = null;
            MethodInfo[] ms = tMgr.GetMethods(ALL);
            for (int i = 0; i < ms.Length; i++)
            {
                if (ms[i].Name == "EnableMod" && ms[i].GetParameters().Length == 3)
                {
                    mEn = ms[i];
                    break;
                }
            }
            if (mEn != null)
            {
                mEn.Invoke(mgr, new object[] { label, enable, null });
                return;
            }
            MethodInfo mSet = mod.GetType().GetMethod("SetEnabledForActiveDlc", ALL, null, new Type[] { typeof(bool) }, null);
            if (mSet != null) mSet.Invoke(mod, new object[] { enable });
        }

        static void MarkDirtyAndSave(object mgr)
        {
            Type tMgr = mgr.GetType();
            FieldInfo fDirty = tMgr.GetField("dirty", ALL);
            if (fDirty != null) { try { fDirty.SetValue(mgr, true); } catch { } }
            MethodInfo mSave = tMgr.GetMethod("Save", ALL, null, Type.EmptyTypes, null);
            if (mSave != null) { try { mSave.Invoke(mgr, null); } catch { } }
        }

        static string CmdModToggle(string arg)
        {
            string[] ps = (arg ?? "").Split('|');
            if (ps.Length < 3) return "ERR args";
            string targetPlat = ps[0].Trim();
            string targetId = ps[1].Trim();
            bool enable = ps[2].Trim() == "1";

            object mgr = GetKModManager();
            if (mgr == null) return "ERR no-mod-manager";
            IList mods = mgr.GetType().GetField("mods", ALL).GetValue(mgr) as IList;
            if (mods == null) return "ERR no-mods-list";

            for (int i = 0; i < mods.Count; i++)
            {
                object mod = mods[i];
                if (mod == null) continue;
                object label = mod.GetType().GetField("label", ALL).GetValue(mod);
                if (label == null) continue;
                string id = label.GetType().GetField("id", ALL).GetValue(label) as string ?? "";
                string plat = label.GetType().GetField("distribution_platform", ALL).GetValue(label).ToString();
                if (string.Equals(id, targetId, StringComparison.OrdinalIgnoreCase) &&
                    (targetPlat.Length == 0 || string.Equals(plat, targetPlat, StringComparison.OrdinalIgnoreCase)))
                {
                    SetModEnabledHelper(mgr, mod, label, enable);
                    MarkDirtyAndSave(mgr);
                    return "OK enabled:" + (enable ? "1" : "0");
                }
            }
            return "ERR not-found";
        }

        static string CmdModEnableAll(string arg)
        {
            string[] ps = (arg ?? "").Split('|');
            bool enable = ps.Length >= 1 && ps[0].Trim() == "1";
            bool keepSelf = ps.Length < 2 || ps[1].Trim() != "0";

            object mgr = GetKModManager();
            if (mgr == null) return "ERR no-mod-manager";
            IList mods = mgr.GetType().GetField("mods", ALL).GetValue(mgr) as IList;
            if (mods == null) return "ERR no-mods-list";

            int changed = 0;
            for (int i = 0; i < mods.Count; i++)
            {
                object mod = mods[i];
                if (mod == null) continue;
                Type tm = mod.GetType();
                object label = tm.GetField("label", ALL).GetValue(mod);
                if (label == null) continue;
                string id = label.GetType().GetField("id", ALL).GetValue(label) as string ?? "";
                PropertyInfo pStatic = tm.GetProperty("staticID", ALL);
                string staticId = pStatic != null ? (pStatic.GetValue(mod, null) as string ?? "") : "";
                if (!enable && keepSelf && IsSelfTrainerMod(id, staticId)) continue;
                SetModEnabledHelper(mgr, mod, label, enable);
                changed++;
            }
            MarkDirtyAndSave(mgr);
            return "OK changed:" + changed.ToString(CultureInfo.InvariantCulture);
        }

        static string CmdModMove(string arg)
        {
            string[] ps = (arg ?? "").Split('|');
            int fromIdx, toIdx;
            if (ps.Length < 2 || !int.TryParse(ps[0].Trim(), out fromIdx) || !int.TryParse(ps[1].Trim(), out toIdx))
                return "ERR args";

            object mgr = GetKModManager();
            if (mgr == null) return "ERR no-mod-manager";
            MethodInfo mReinsert = null;
            MethodInfo[] ms = mgr.GetType().GetMethods(ALL);
            for (int i = 0; i < ms.Length; i++)
            {
                if (ms[i].Name == "Reinsert" && ms[i].GetParameters().Length == 4)
                {
                    mReinsert = ms[i];
                    break;
                }
            }
            if (mReinsert == null) return "ERR no-reinsert";
            mReinsert.Invoke(mgr, new object[] { fromIdx, toIdx, false, null });
            MarkDirtyAndSave(mgr);
            return "OK moved";
        }

        static void CopyDirRecursiveSafe(string srcDir, string dstDir)
        {
            if (!Directory.Exists(srcDir)) return;
            Directory.CreateDirectory(dstDir);
            string[] files = Directory.GetFiles(srcDir);
            for (int i = 0; i < files.Length; i++)
            {
                string dst = Path.Combine(dstDir, Path.GetFileName(files[i]));
                try { File.Copy(files[i], dst, true); }
                catch { }
            }
            string[] dirs = Directory.GetDirectories(srcDir);
            for (int i = 0; i < dirs.Length; i++)
            {
                CopyDirRecursiveSafe(dirs[i], Path.Combine(dstDir, Path.GetFileName(dirs[i])));
            }
        }

        static string CmdModUpdate(string arg)
        {
            string mode = (arg ?? "").Trim();
            if (mode.Length == 0) mode = "outdated";

            object mgr = GetKModManager();
            if (mgr == null) return "ERR no-mod-manager";
            IList mods = mgr.GetType().GetField("mods", ALL).GetValue(mgr) as IList;
            if (mods == null) return "ERR no-mods-list";

            Type tSteamUgc; ConstructorInfo cPubId; MethodInfo mGetState, mGetInstall, mDownload;
            ResolveSteamUgcApi(out tSteamUgc, out cPubId, out mGetState, out mGetInstall, out mDownload);
            if (tSteamUgc == null || cPubId == null || mGetState == null)
                return "ERR steam-unavailable";

            MethodInfo mReinstall = mgr.GetType().GetMethod("Reinstall", ALL);
            int requested = 0, synced = 0, downloading = 0;

            for (int i = 0; i < mods.Count; i++)
            {
                object mod = mods[i];
                if (mod == null) continue;
                Type tm = mod.GetType();
                object label = tm.GetField("label", ALL).GetValue(mod);
                if (label == null) continue;
                Type tl = label.GetType();
                string plat = tl.GetField("distribution_platform", ALL).GetValue(label).ToString();
                if (!string.Equals(plat, "Steam", StringComparison.OrdinalIgnoreCase)) continue;
                string id = tl.GetField("id", ALL).GetValue(label) as string ?? "";
                ulong pubIdVal;
                if (!ulong.TryParse(id, NumberStyles.Integer, CultureInfo.InvariantCulture, out pubIdVal)) continue;

                bool singleMatch = string.Equals(id, mode, StringComparison.OrdinalIgnoreCase);
                if (!singleMatch && !string.Equals(mode, "all", StringComparison.OrdinalIgnoreCase) && !string.Equals(mode, "outdated", StringComparison.OrdinalIgnoreCase))
                    continue;

                object pubId = cPubId.Invoke(new object[] { pubIdVal });
                uint state = 0u;
                try { state = Convert.ToUInt32(mGetState.Invoke(null, new object[] { pubId }), CultureInfo.InvariantCulture); } catch { }
                long instTs = 0;
                try { instTs = Convert.ToInt64(tl.GetField("version", ALL).GetValue(label), CultureInfo.InvariantCulture); } catch { }
                long steamTs = 0;
                string steamFolder = "";
                if (mGetInstall != null)
                {
                    try
                    {
                        object[] args = new object[] { pubId, (ulong)0, "", (uint)1024, (uint)0 };
                        if ((bool)mGetInstall.Invoke(null, args))
                        {
                            steamFolder = args[2] as string ?? "";
                            steamTs = Convert.ToInt64(args[4], CultureInfo.InvariantCulture);
                        }
                    }
                    catch { }
                }

                bool isOutdated = ((state & 8u) != 0u) || (steamTs > 0 && instTs > 1000000000L && steamTs > instTs);
                if (string.Equals(mode, "outdated", StringComparison.OrdinalIgnoreCase) && !isOutdated) continue;

                if (mDownload != null)
                {
                    try
                    {
                        mDownload.Invoke(null, new object[] { pubId, true });
                        requested++;
                    }
                    catch { }
                }

                uint stateAfter = state;
                try { stateAfter = Convert.ToUInt32(mGetState.Invoke(null, new object[] { pubId }), CultureInfo.InvariantCulture); } catch { }
                if ((stateAfter & 48u) != 0u) downloading++;

                if (!string.IsNullOrEmpty(steamFolder) && Directory.Exists(steamFolder) && (singleMatch || isOutdated || steamTs > instTs))
                {
                    try
                    {
                        PropertyInfo pPath = tl.GetProperty("install_path", ALL);
                        string dstPath = pPath != null ? (pPath.GetValue(label, null) as string ?? "") : "";
                        if (!string.IsNullOrEmpty(dstPath))
                        {
                            CopyDirRecursiveSafe(steamFolder, dstPath);
                            FieldInfo fVer = tl.GetField("version", ALL);
                            if (fVer != null && steamTs > 0) fVer.SetValue(label, steamTs);
                            tm.GetField("label", ALL).SetValue(mod, label);
                            synced++;
                        }
                    }
                    catch
                    {
                        if (mReinstall != null) { try { mReinstall.Invoke(mgr, new object[] { mod }); } catch { } }
                    }
                }
            }

            if (synced > 0) MarkDirtyAndSave(mgr);
            bool dirty = false;
            try { dirty = Convert.ToBoolean(mgr.GetType().GetField("dirty", ALL).GetValue(mgr), CultureInfo.InvariantCulture); } catch { }
            return string.Format(CultureInfo.InvariantCulture, "OK requested:{0}|synced:{1}|downloading:{2}|dirty:{3}",
                requested, synced, downloading, dirty ? "1" : "0");
        }

        static string CmdModPresetApply(string arg)
        {
            string[] ps = (arg ?? "").Split('|');
            if (ps.Length < 2) return "ERR args";
            bool keepSelf = ps[0].Trim() != "0";
            string[] rawKeys = ps[1].Split(new char[] { ',' }, StringSplitOptions.RemoveEmptyEntries);
            HashSet<string> keySet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < rawKeys.Length; i++) keySet.Add(rawKeys[i].Trim());

            object mgr = GetKModManager();
            if (mgr == null) return "ERR no-mod-manager";
            IList mods = mgr.GetType().GetField("mods", ALL).GetValue(mgr) as IList;
            if (mods == null) return "ERR no-mods-list";

            int enCount = 0, disCount = 0;
            for (int i = 0; i < mods.Count; i++)
            {
                object mod = mods[i];
                if (mod == null) continue;
                Type tm = mod.GetType();
                object label = tm.GetField("label", ALL).GetValue(mod);
                if (label == null) continue;
                string id = label.GetType().GetField("id", ALL).GetValue(label) as string ?? "";
                PropertyInfo pStatic = tm.GetProperty("staticID", ALL);
                string staticId = pStatic != null ? (pStatic.GetValue(mod, null) as string ?? "") : "";
                bool want = keySet.Contains(id) || (!string.IsNullOrEmpty(staticId) && keySet.Contains(staticId));
                if (!want && keepSelf && IsSelfTrainerMod(id, staticId)) want = true;
                SetModEnabledHelper(mgr, mod, label, want);
                if (want) enCount++; else disCount++;
            }
            MarkDirtyAndSave(mgr);
            return string.Format(CultureInfo.InvariantCulture, "OK enabled:{0}|disabled:{1}", enCount, disCount);
        }

        sealed class HelperDlcMeta
        {
            public readonly string Id;
            public readonly string SteamAppId;
            public readonly bool IsCosmetic;
            public readonly string FallbackTitle;
            public HelperDlcMeta(string id, string appId, bool isCosmetic, string fallback)
            {
                Id = id;
                SteamAppId = appId;
                IsCosmetic = isCosmetic;
                FallbackTitle = fallback;
            }
        }

        static readonly HelperDlcMeta[] s_knownDlcMeta = new HelperDlcMeta[]
        {
            new HelperDlcMeta("EXPANSION1_ID", "1452490", false, "眼冒金星！"),
            new HelperDlcMeta("DLC2_ID", "2952300", false, "寒霜行星包"),
            new HelperDlcMeta("DLC3_ID", "3302470", false, "仿生增幅包"),
            new HelperDlcMeta("DLC4_ID", "3655420", false, "史前行星包"),
            new HelperDlcMeta("DLC5_ID", "4310080", false, "水生行星包"),
            new HelperDlcMeta("COSMETIC1_ID", "4157740", true, "中子装扮包"),
            new HelperDlcMeta("COSMETIC2_ID", "5315880", true, "经典小动物装扮包")
        };

        static readonly Dictionary<string, bool> s_dlcBootActive = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
        static bool s_dlcBootCaptured;

        static HelperDlcMeta FindDlcMeta(string id)
        {
            for (int i = 0; i < s_knownDlcMeta.Length; i++)
                if (string.Equals(s_knownDlcMeta[i].Id, id, StringComparison.OrdinalIgnoreCase))
                    return s_knownDlcMeta[i];
            return null;
        }

        static Type ResolveDlcManagerType()
        {
            if (s_tDlcManager != null) return s_tDlcManager;
            if (s_asmFp != null) s_tDlcManager = s_asmFp.GetType("DlcManager", false);
            if (s_tDlcManager == null && s_asmCs != null) s_tDlcManager = s_asmCs.GetType("DlcManager", false);
            return s_tDlcManager;
        }

        static Type ResolveKPlayerPrefsType()
        {
            if (s_asmFp != null)
            {
                Type t = s_asmFp.GetType("KPlayerPrefs", false);
                if (t != null) return t;
            }
            if (s_asmCs != null) return s_asmCs.GetType("KPlayerPrefs", false);
            return null;
        }

        static bool SafeInvokeDlcBool(Type tDlc, string methodName, string dlcId, bool fallback)
        {
            if (tDlc == null) return fallback;
            try
            {
                MethodInfo m = tDlc.GetMethod(methodName, ALL, null, new Type[] { typeof(string) }, null);
                if (m != null) return Convert.ToBoolean(m.Invoke(null, new object[] { dlcId }), CultureInfo.InvariantCulture);
            }
            catch { }
            return fallback;
        }

        static bool SafeReadKppDlcEnabled(Type tKpp, string dlcId)
        {
            if (tKpp == null) return true;
            try
            {
                MethodInfo mGet = tKpp.GetMethod("GetInt", ALL, null, new Type[] { typeof(string), typeof(int) }, null);
                if (mGet != null)
                {
                    int v = Convert.ToInt32(mGet.Invoke(null, new object[] { dlcId + ".ENABLED", 1 }), CultureInfo.InvariantCulture);
                    return v != 0;
                }
            }
            catch { }
            return true;
        }

        static void EnsureDlcBootSnapshot(Type tDlc)
        {
            if (s_dlcBootCaptured) return;
            s_dlcBootCaptured = true;
            for (int i = 0; i < s_knownDlcMeta.Length; i++)
            {
                string id = s_knownDlcMeta[i].Id;
                bool active = SafeInvokeDlcBool(tDlc, "IsContentSubscribed", id, false);
                s_dlcBootActive[id] = active;
            }
        }

        static bool IsDlcConfigDirty(Type tDlc, Type tKpp)
        {
            EnsureDlcBootSnapshot(tDlc);
            for (int i = 0; i < s_knownDlcMeta.Length; i++)
            {
                string id = s_knownDlcMeta[i].Id;
                bool installed = SafeInvokeDlcBool(tDlc, "CheckPlatformSubscription", id, false);
                if (!installed) installed = SafeInvokeDlcBool(tDlc, "CheckForDLCFileInstallation", id, false);
                if (!installed) continue;
                bool bootOn;
                s_dlcBootActive.TryGetValue(id, out bootOn);
                bool cfgOn = SafeReadKppDlcEnabled(tKpp, id);
                if (bootOn != cfgOn) return true;
            }
            return false;
        }

        static string GetKppPathSafe(Type tKpp)
        {
            if (tKpp != null)
            {
                try
                {
                    MethodInfo m = tKpp.GetMethod("GetPath", ALL, null, Type.EmptyTypes, null);
                    if (m != null)
                    {
                        string p = m.Invoke(null, null) as string;
                        if (!string.IsNullOrEmpty(p)) return p;
                    }
                }
                catch { }
            }
            try
            {
                return Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
                    "Klei", "OxygenNotIncluded", "kplayerprefs.yaml");
            }
            catch { return ""; }
        }

        static bool IsInSaveSafe()
        {
            try
            {
                Type tGame = s_asmCs != null ? s_asmCs.GetType("Game", false) : null;
                if (tGame == null) return false;
                PropertyInfo pInst = tGame.GetProperty("Instance", ALL);
                object gInst = pInst != null ? pInst.GetValue(null, null) : null;
                if (gInst == null)
                {
                    FieldInfo fInst = tGame.GetField("Instance", ALL);
                    gInst = fInst != null ? fInst.GetValue(null) : null;
                }
                return gInst != null;
            }
            catch { return false; }
        }

        static string CmdDlcList()
        {
            Type tDlc = ResolveDlcManagerType();
            if (tDlc == null) return "ERR no-dlc-api";
            Type tKpp = ResolveKPlayerPrefsType();
            EnsureDlcBootSnapshot(tDlc);

            bool dirty = IsDlcConfigDirty(tDlc, tKpp);
            bool inSave = IsInSaveSafe();
            string prefsPath = GetKppPathSafe(tKpp).Replace('|', '/');

            StringBuilder sb = new StringBuilder(1024);
            sb.Append("OK dirty:").Append(dirty ? "1" : "0")
              .Append("|inSave:").Append(inSave ? "1" : "0")
              .Append("|prefs:").Append(prefsPath);

            MethodInfo mTitle = tDlc.GetMethod("GetDlcTitleNoFormatting", ALL, null, new Type[] { typeof(string) }, null);
            for (int i = 0; i < s_knownDlcMeta.Length; i++)
            {
                HelperDlcMeta meta = s_knownDlcMeta[i];
                bool installed = SafeInvokeDlcBool(tDlc, "CheckPlatformSubscription", meta.Id, false);
                if (!installed) installed = SafeInvokeDlcBool(tDlc, "CheckForDLCFileInstallation", meta.Id, false);
                bool owned = SafeInvokeDlcBool(tDlc, "IsContentOwned", meta.Id, installed);
                bool active;
                s_dlcBootActive.TryGetValue(meta.Id, out active);
                bool configured = installed ? SafeReadKppDlcEnabled(tKpp, meta.Id) : false;

                string title = meta.FallbackTitle;
                if (mTitle != null)
                {
                    try
                    {
                        string t = mTitle.Invoke(null, new object[] { meta.Id }) as string;
                        if (!string.IsNullOrEmpty(t)) title = t;
                    }
                    catch { }
                }
                title = title.Replace('\t', ' ').Replace('\r', ' ').Replace('\n', ' ').Trim();

                sb.Append('\n')
                  .Append(meta.Id).Append('\t')
                  .Append(meta.SteamAppId).Append('\t')
                  .Append(meta.IsCosmetic ? "1" : "0").Append('\t')
                  .Append(owned ? "1" : "0").Append('\t')
                  .Append(installed ? "1" : "0").Append('\t')
                  .Append(active ? "1" : "0").Append('\t')
                  .Append(configured ? "1" : "0").Append('\t')
                  .Append(title);
            }
            return sb.ToString();
        }

        static string CmdDlcSet(string arg)
        {
            string raw = (arg ?? "").Trim();
            if (raw.Length == 0) return "ERR args";

            Type tDlc = ResolveDlcManagerType();
            if (tDlc == null) return "ERR no-dlc-api";
            Type tKpp = ResolveKPlayerPrefsType();
            if (tKpp == null) return "ERR no-kplayerprefs";
            MethodInfo mSetInt = tKpp.GetMethod("SetInt", ALL, null, new Type[] { typeof(string), typeof(int) }, null);
            MethodInfo mSave = tKpp.GetMethod("Save", ALL, null, Type.EmptyTypes, null);
            if (mSetInt == null || mSave == null) return "ERR no-kplayerprefs-methods";

            EnsureDlcBootSnapshot(tDlc);

            // Support both single "<id>|<0|1>" and batch "<id>=<0|1>,<id>=<0|1>"
            List<KeyValuePair<string, bool>> updates = new List<KeyValuePair<string, bool>>();
            if (raw.IndexOf('|') >= 0 && raw.IndexOf(',') < 0 && raw.IndexOf('=') < 0)
            {
                string[] ps = raw.Split('|');
                if (ps.Length < 2) return "ERR args";
                updates.Add(new KeyValuePair<string, bool>(ps[0].Trim(), ps[1].Trim() != "0"));
            }
            else
            {
                string[] items = raw.Split(new char[] { ',' }, StringSplitOptions.RemoveEmptyEntries);
                for (int i = 0; i < items.Length; i++)
                {
                    int eq = items[i].IndexOf('=');
                    if (eq <= 0) return "ERR args";
                    string k = items[i].Substring(0, eq).Trim();
                    string v = items[i].Substring(eq + 1).Trim();
                    updates.Add(new KeyValuePair<string, bool>(k, v != "0"));
                }
            }
            if (updates.Count == 0) return "ERR args";

            List<string> applied = new List<string>();
            for (int i = 0; i < updates.Count; i++)
            {
                string id = updates[i].Key;
                bool en = updates[i].Value;
                HelperDlcMeta meta = FindDlcMeta(id);
                if (meta == null) return "ERR unknown-dlc " + id;

                bool installed = SafeInvokeDlcBool(tDlc, "CheckPlatformSubscription", meta.Id, false);
                if (!installed) installed = SafeInvokeDlcBool(tDlc, "CheckForDLCFileInstallation", meta.Id, false);
                bool owned = SafeInvokeDlcBool(tDlc, "IsContentOwned", meta.Id, installed);
                if (!installed && !owned) return "ERR not-owned " + meta.Id;
                if (!installed) return "ERR not-installed " + meta.Id;

                mSetInt.Invoke(null, new object[] { meta.Id + ".ENABLED", en ? 1 : 0 });
                applied.Add(meta.Id + "=" + (en ? "1" : "0"));
            }

            mSave.Invoke(null, null);
            bool dirty = IsDlcConfigDirty(tDlc, tKpp);
            return "OK " + string.Join(",", applied.ToArray()) + "|dirty:" + (dirty ? "1" : "0");
        }

        static string CmdDlcRestart()
        {
            Type tKpp = ResolveKPlayerPrefsType();
            if (tKpp != null)
            {
                try
                {
                    MethodInfo mSave = tKpp.GetMethod("Save", ALL, null, Type.EmptyTypes, null);
                    if (mSave != null) mSave.Invoke(null, null);
                }
                catch { }
            }

            Type tApp = s_asmFp != null ? s_asmFp.GetType("App", false) : null;
            if (tApp == null && s_asmCs != null) tApp = s_asmCs.GetType("App", false);
            if (tApp == null) return "ERR no-app-restart";

            FieldInfo fInst = tApp.GetField("instance", ALL);
            object appInst = fInst != null ? fInst.GetValue(null) : null;
            if (appInst == null) return "ERR no-app-instance";

            MethodInfo mRestart = tApp.GetMethod("Restart", ALL, null, Type.EmptyTypes, null);
            if (mRestart == null) return "ERR no-app-restart";

            mRestart.Invoke(appInst, null);
            return "OK restarting";
        }
    }
}
