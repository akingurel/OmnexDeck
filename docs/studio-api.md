# Studio HTTP contract (implementation authority)
All paths auth/pinnedUSB. JSON camelCase. Existing v1 remains for setup. POST mutations require fresh UUID X-Request-Id. All names/IDs as core Workspace.cs. Host validation is authoritative.
GET /v2/workspace -> WorkspaceDocument (schemaVersion2,revision,selectedProfileId,profiles). revision0/profiles[] means import old phone config once.
POST /v2/workspace/import {profiles:[legacyDeckPreferences profiles JSON],selectedId:string} -> WorkspaceDocument.409 if another editor already initialized: GETworkspace. Does not change pairing.
POST /v2/workspace/save {expectedRevision:long,document:WorkspaceDocument} -> savedWorkspace.409 means reload and preserve/report draft, no blindretry.400 validation.error.
GET /v2/catalog -> {items:[{id,name,kind}]} (icons lazy).
GET /v2/icon/{id} -> {png:base64PNG}; id catalogopaque OR assetopaque (without asset:).404 unavailable. Cachebyid.
GET /v2/status -> {sampledAt,computer,cpuLoad,memoryLoad,sensors:[{id,hardware,kind,name,unit,value}],warning,sampleAgeSeconds,workspaceRevision,audio:{volume,muted,microphoneMuted,outputs:[{id,name,isDefault}],error},media:{title,artist,application,playing,available,error},history:[{sampledAt,cpuLoad,gpuLoad,memoryLoad,cpuTemp,gpuTemp}],sensorElevated:bool,autoPages:[pageId]}  autoPages = pages whose autoApps contain the Windows foreground process (max one per profile); the process name itself is never sent.
POST /v2/execute/{tileId} {} -> {ok:true,message:string,result?:memoryCleanResult}. Execute only persisted tileIDs. No activeprofile restriction; allsaved IDs allowed.400invalid,404missing,409duplicate,429busy/cooldown. memory result fields unchanged oldAPI.
POST /v2/system/{action} {value?:number,enabled?:bool,deviceId?:string,command?:string} -> {ok:true,message,result?}. actions volume, mute, microphone, output, media(command playPause,next,previous), memoryClean.
GET polling/status2sec, clear live data>10sec even operationqueue busy. Separate command and poll executors. Never send queued action afterpause. One commandatonce. Action unknown on timeout no fakefailure; deferred result resume.
Workspace limits profiles20/name24; pages12/name24; tiles18/name32; grid6x3; tile spansints. Palette navy/blue/coral/mint/purple/amber. Icons default16keys+auto/asset:opaque; app icons resolved via Action.target ifkindapp. Type fields coreWorkspace authoritative. Phone keeps chosenprofile/page IDs local; only defaults fromselectedProfileId.

Phone authoring boundary: new hotkey/sequence/folder/legacyApp definitions are Windows-only. Phone may preserve or reuse existing saved definitions and edit labels/icons/colors, apps/media/websites. Backend validates this independently. Store recovery blocks phone migration/save until Windows explicitly recovers. Total workspace JSON <=512KB in addition to per-list limits.

Page.autoApps: up to 8 lower-case process file names (code.exe), unique per profile. Windows Studio only; phone saves keep the host value for existing pages and get [] for new ones.
