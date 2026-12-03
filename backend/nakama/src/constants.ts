// Shared constants. All files are compiled into one script (tsc outFile), as Nakama's JS runtime expects.

const SYSTEM_USER_ID = '00000000-0000-0000-0000-000000000000';

const COLLECTION_PROFILE = 'profile';
const COLLECTION_INVENTORY = 'inventory';
const COLLECTION_ASSIGNMENT = 'assignment';
const COLLECTION_ROOMS = 'rooms';
const COLLECTION_MATCH_RESULTS = 'match_results';
const COLLECTION_REPORTS = 'reports';
const COLLECTION_RATE_LIMIT = 'rate_limit';

const KEY_STATE = 'state';
const KEY_OWNED = 'owned';
const KEY_CURRENT = 'current';

const LEADERBOARD_WEEKLY = 'weekly_fame';
const LEADERBOARD_WEEKLY_RESET = '0 0 * * 1'; // Mondays 00:00 UTC

const CURRENCY_COINS = 'coins';

const NOTIFY_MATCH_READY = 100;
const NOTIFY_ROOM_STARTED = 101;

const MAX_PLAYERS = 12;
const MIN_MATCHMAKER_COUNT = 2;
const ROOM_CODE_ALPHABET = 'ABCDEFGHJKMNPQRSTUVWXYZ23456789'; // no 0/O, 1/I/L
const ROOM_CODE_LENGTH = 6;
const ROOM_TTL_SEC = 2 * 60 * 60;
const TICKET_TTL_SEC = 120;
const ASSIGNMENT_TTL_SEC = 30 * 60;

const RPC = {
  profileGet: 'profile_get',
  profileSetName: 'profile_set_name',
  onboardingComplete: 'onboarding_complete',
  tutorialComplete: 'tutorial_complete',
  privacySetConsent: 'privacy_set_consent',
  accountDelete: 'account_delete',
  catalogList: 'catalog_list',
  cosmeticPurchase: 'cosmetic_purchase',
  cosmeticEquip: 'cosmetic_equip',
  leaderboardGet: 'leaderboard_get',
  roomCreate: 'room_create',
  roomJoin: 'room_join',
  roomLeave: 'room_leave',
  roomStart: 'room_start',
  matchPractice: 'match_practice',
  matchActive: 'match_active',
  matchResultSubmit: 'match_result_submit',
  reportPlayer: 'report_player',
  blockPlayer: 'block_player',
  unblockPlayer: 'unblock_player',
  blockedList: 'blocked_list',
  analyticsTrack: 'analytics_track',
};
