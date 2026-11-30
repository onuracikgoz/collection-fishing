import {
  afterAuthenticateCustom,
  afterAuthenticateDevice,
  afterAuthenticateFacebook,
  afterAuthenticateGoogle,
  afterAuthenticateSteam,
  afterLinkCustom,
  afterLinkDevice,
  afterLinkFacebook,
  afterLinkGoogle,
  afterUnlinkCustom,
  afterUnlinkDevice,
  afterUnlinkFacebook,
  afterUnlinkGoogle,
  afterUnlinkSteam,
  beforeAuthenticateDevice,
  beforeLinkSteam,
} from './hooks/auth';
import { rpcAccountDeleteCancel, rpcAccountDeleteRequest, rpcAccountDeleteStatus } from './rpc/accountDelete';
import { rpcGetLocale } from './rpc/getLocale';
import { rpcReportPlayer, rpcWhisperSend, rpcWhisperSettings } from './rpc/whisper';
import { rpcTransferCodeCreate, rpcTransferCodeRedeem } from './rpc/transferCode';
import { ensureServers } from './match/servers';
import {
  worldInit,
  worldJoin,
  worldJoinAttempt,
  worldLeave,
  worldLoop,
  worldSignal,
  worldTerminate,
} from './match/world';
import { INTERIORS, WORLD } from './config';
import { LAKE } from './data/lake-map';
import { checkAreaRules } from './rules/interiors';
import { rpcHealthcheck } from './rpc/healthcheck';
import { rpcListServers } from './rpc/listServers';
import { rpcGetInventory } from './rpc/getInventory';
import { rpcGetBook } from './rpc/getBook';
import { rpcGetProfile, rpcSetProfile } from './rpc/profile';
import { rpcFriendsStatus } from './rpc/friendsStatus';
import { rpcGetCatalog } from './rpc/getCatalog';
import { rpcGetContent, rpcGetItemArt } from './rpc/getContent';
import { rpcGetWardrobe } from './rpc/wardrobe';
import { rpcAdminWardrobeGet, rpcAdminWardrobeGive, rpcAdminWardrobeTake } from './admin/wardrobe';
import {
  rpcAdminArtGet,
  rpcAdminArtPut,
  rpcAdminContent,
  rpcAdminImport,
  rpcAdminLocaleGet,
  rpcAdminLocaleSave,
  rpcAdminWardrobePartSave, rpcAdminWardrobeMaterialSave, rpcAdminWardrobeMaterialDelete,
  rpcAdminItemDelete,
  rpcAdminItemPurge,
  rpcAdminItemSave,
  rpcAdminSetSave,
  rpcAdminSettingsSave,
} from './admin/rpc';
import { isDevEnabled } from './debug/gate';
import {
  rpcDevBook,
  rpcDevCraftPreview,
  rpcDevTrades,
  rpcDevEnergy,
  rpcDevFriends,
  rpcDevGive,
  rpcDevInfo,
  rpcDevItemDelete,
  rpcDevItemEdit,
  rpcDevLive,
  rpcDevPlayer,
  rpcDevProfile,
  rpcDevReel,
  rpcDevReset,
  rpcDevSimCatch,
  rpcDevStacks,
  rpcDevSuspects,
  rpcDevUsers,
  rpcDevWallet,
  rpcDevWatch,
  rpcDevWorld,
  rpcDevXp,
} from './debug/rpc';

// Nakama finds handlers by their global function names, so every handler is
// passed here directly as a top-level function, never wrapped.
function InitModule(
  ctx: nkruntime.Context,
  logger: nkruntime.Logger,
  nk: nkruntime.Nakama,
  initializer: nkruntime.Initializer,
) {
  // A map the venue rules cannot run on stops the module from loading (docs/protokol.md "Harita dosyası").
  const mapErrors = checkAreaRules(LAKE.outdoor, LAKE.interiors, WORLD.viewLeaveRadius + 1, INTERIORS);
  if (mapErrors.length) throw new Error(`map ${LAKE.id}: ${mapErrors.join('; ')}`);
  initializer.registerRpc('healthcheck', rpcHealthcheck);
  initializer.registerRpc('list_servers', rpcListServers);
  initializer.registerRpc('get_inventory', rpcGetInventory);
  initializer.registerRpc('get_book', rpcGetBook);
  initializer.registerRpc('get_profile', rpcGetProfile);
  initializer.registerRpc('set_profile', rpcSetProfile);
  initializer.registerRpc('friends_status', rpcFriendsStatus);
  initializer.registerRpc('get_catalog', rpcGetCatalog);
  initializer.registerRpc('get_content', rpcGetContent);
  initializer.registerRpc('get_item_art', rpcGetItemArt);
  initializer.registerRpc('get_locale', rpcGetLocale);
  initializer.registerRpc('get_wardrobe', rpcGetWardrobe);
  initializer.registerBeforeAuthenticateDevice(beforeAuthenticateDevice);
  initializer.registerAfterAuthenticateDevice(afterAuthenticateDevice);
  initializer.registerRpc('transfer_code_create', rpcTransferCodeCreate);
  initializer.registerRpc('transfer_code_redeem', rpcTransferCodeRedeem);
  initializer.registerAfterAuthenticateGoogle(afterAuthenticateGoogle);
  initializer.registerAfterAuthenticateFacebook(afterAuthenticateFacebook);
  initializer.registerAfterAuthenticateSteam(afterAuthenticateSteam);
  initializer.registerAfterAuthenticateCustom(afterAuthenticateCustom);
  initializer.registerRpc('account_delete_request', rpcAccountDeleteRequest);
  initializer.registerRpc('account_delete_cancel', rpcAccountDeleteCancel);
  initializer.registerRpc('account_delete_status', rpcAccountDeleteStatus);
  initializer.registerRpc('whisper_send', rpcWhisperSend);
  initializer.registerRpc('whisper_settings', rpcWhisperSettings);
  initializer.registerRpc('report_player', rpcReportPlayer);
  initializer.registerBeforeLinkSteam(beforeLinkSteam);
  initializer.registerAfterLinkDevice(afterLinkDevice);
  initializer.registerAfterLinkGoogle(afterLinkGoogle);
  initializer.registerAfterLinkFacebook(afterLinkFacebook);
  initializer.registerAfterLinkCustom(afterLinkCustom);
  initializer.registerAfterUnlinkDevice(afterUnlinkDevice);
  initializer.registerAfterUnlinkGoogle(afterUnlinkGoogle);
  initializer.registerAfterUnlinkFacebook(afterUnlinkFacebook);
  initializer.registerAfterUnlinkSteam(afterUnlinkSteam);
  initializer.registerAfterUnlinkCustom(afterUnlinkCustom);
  initializer.registerMatch('world', {
    matchInit: worldInit,
    matchJoinAttempt: worldJoinAttempt,
    matchJoin: worldJoin,
    matchLeave: worldLeave,
    matchLoop: worldLoop,
    matchTerminate: worldTerminate,
    matchSignal: worldSignal,
  });
  // Developer dashboard RPCs (tools/dev-dashboard). Nakama only finds registrations
  // written straight in InitModule, so they are always registered, but every one
  // refuses to run unless DEV_TOOLS=true (local.yml). Test and live configs leave it out.
  initializer.registerRpc('dev_info', rpcDevInfo);
  initializer.registerRpc('dev_users', rpcDevUsers);
  initializer.registerRpc('dev_player', rpcDevPlayer);
  initializer.registerRpc('dev_give', rpcDevGive);
  initializer.registerRpc('dev_item_edit', rpcDevItemEdit);
  initializer.registerRpc('dev_item_delete', rpcDevItemDelete);
  initializer.registerRpc('dev_stacks', rpcDevStacks);
  initializer.registerRpc('dev_wallet', rpcDevWallet);
  initializer.registerRpc('dev_energy', rpcDevEnergy);
  initializer.registerRpc('dev_xp', rpcDevXp);
  initializer.registerRpc('dev_book', rpcDevBook);
  initializer.registerRpc('dev_profile', rpcDevProfile);
  initializer.registerRpc('dev_friends', rpcDevFriends);
  initializer.registerRpc('dev_reset', rpcDevReset);
  initializer.registerRpc('dev_world', rpcDevWorld);
  initializer.registerRpc('dev_live', rpcDevLive);
  initializer.registerRpc('dev_sim_catch', rpcDevSimCatch);
  initializer.registerRpc('dev_reel', rpcDevReel);
  initializer.registerRpc('dev_craft_preview', rpcDevCraftPreview);
  initializer.registerRpc('dev_trades', rpcDevTrades);
  initializer.registerRpc('dev_suspects', rpcDevSuspects);
  initializer.registerRpc('dev_watch', rpcDevWatch);
  // Admin panel RPCs (tools/admin). They only answer server-to-server calls made with the
  // runtime http_key; a player session is always refused (admin/rpc.ts).
  initializer.registerRpc('admin_content', rpcAdminContent);
  initializer.registerRpc('admin_art_get', rpcAdminArtGet);
  initializer.registerRpc('admin_item_save', rpcAdminItemSave);
  initializer.registerRpc('admin_item_delete', rpcAdminItemDelete);
  initializer.registerRpc('admin_item_purge', rpcAdminItemPurge);
  initializer.registerRpc('admin_set_save', rpcAdminSetSave);
  initializer.registerRpc('admin_settings_save', rpcAdminSettingsSave);
  initializer.registerRpc('admin_art_put', rpcAdminArtPut);
  initializer.registerRpc('admin_import', rpcAdminImport);
  initializer.registerRpc('admin_locale_get', rpcAdminLocaleGet);
  initializer.registerRpc('admin_locale_save', rpcAdminLocaleSave);
  initializer.registerRpc('admin_wardrobe_part_save', rpcAdminWardrobePartSave);
  initializer.registerRpc('admin_wardrobe_material_save', rpcAdminWardrobeMaterialSave);
  initializer.registerRpc('admin_wardrobe_material_delete', rpcAdminWardrobeMaterialDelete);
  initializer.registerRpc('admin_wardrobe_get', rpcAdminWardrobeGet);
  initializer.registerRpc('admin_wardrobe_give', rpcAdminWardrobeGive);
  initializer.registerRpc('admin_wardrobe_take', rpcAdminWardrobeTake);
  if (isDevEnabled(ctx)) logger.warn('DEV_TOOLS on: dev_* RPCs work. Never enable this on a test or live server.');
  try {
    ensureServers(nk, logger);
  } catch (e) {
    // list_servers creates them on first call instead.
    logger.warn('Could not create servers at startup: %s', String(e));
  }
  logger.info('CollectionGame server module loaded');
}

// Keeps InitModule in the bundle; Nakama looks it up by name.
// @ts-ignore
!InitModule && InitModule.bind(null);
