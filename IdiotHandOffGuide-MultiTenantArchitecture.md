# Idiot Hand-Off Guide: Multi-Tenant Corporate/Factory Workspace, Serverless Transcript Sync, Filtered Local RAG & 1-Call/2-Call AI Memory Routing

> **Purpose**: Self-contained, copy-paste-exact implementation guide across `arture-appsite`, `Arture-AR-6000.4.0f1`, and `ConversationalAIOpenSource` to transition Arture from a single-pump demo + persistent-relay prototype into a **multi-tenant corporate/factory platform** with **serverless MongoDB transcript persistence**, **corporate-owner dashboard sorting/filtering & clickable worker/machine session logs**, **corporation/factory-tagged VectorDB ingestion & startup local-cache sync**, and **AI-memory manual manifest injection for 1-call vs 2-call realtime routing**.

---

## A. Overview

### Target Outcomes
1. **Multi-Tenant Corporate & Factory Hierarchy (`arture-appsite`)**:
   - New MongoDB collections `arture_corporations` and `arture_factories`, plus `corporationId` / `corporationCode` / `factoryId` / `factoryCode` scoping on `arture_users`, `arture_machines`, `arture_technicians`, `arture_maintenance_logs`, and `arture_conversations`.
   - New `corporate_owner` role on `/login` & `/api/auth/signup` (alongside `admin` and `technician`).
   - Safe lifting of `isPumpDemo` (`src/lib/demo-machine.ts`) so demo accounts (`admin@arture.demo`, `guest@arture.demo`, or `user.demoAccount === true`) preserve existing single-pump test behavior (`tests/water-pump.test.ts`), while `corporate_owner` and production admins manage multiple factories, machines, and workers.
   - Real default seeded entities (never `"Default User"`): Corporation `CORP-ARTURE-MFG` (`Arture Precision Manufacturing`), Factory `FAC-PUNE-01` (`Pune Pump Plant 01`), and real worker `"Asha Mehta"` (`+91 90000 00001`).

2. **Serverless Transcript & Tool Log Upload (Zero Relay Dependency in Direct Mode)**:
   - New fail-closed endpoint `POST /api/conversations/ingest` in `arture-appsite` accepting periodic and end-of-session batches (`arture_conversations` + idempotent `arture_conversation_events` upserts) tagged with `worker`, `timestamp`, `factory`, `corporation`, and `taskType` (`Education`, `Maintenance`, `Operation`, `Inspection`, `Troubleshooting`, `General`).
   - New Unity component [`ConversationTranscriptUploader`](file:///d:/ThisPC/Documents/ArtureUnity/Arture-AR-6000.4.0f1/Packages/com.convai.openai/Runtime/Scripts/ConversationTranscriptUploader.cs) wired cleanly to [`RealtimeConversationManager`](file:///d:/ThisPC/Documents/ArtureUnity/Arture-AR-6000.4.0f1/Packages/com.convai.openai/Runtime/Scripts/RealtimeConversationManager.cs) (`onUserTranscript`, `AgentItemFinished`, new `ToolCallCompleted` event) and `RagConversationBridge` (`onRagQueryStarted`, `onRagResultsReceived`).
   - Flushes every `transcriptSyncIntervalSeconds` (default `120s`), on `Shutdown` / `OnDisable` / `OnApplicationQuit`, and spools failed/offline payloads to `Application.persistentDataPath/pending_transcripts/` for automatic retry on next launch.

3. **Dashboard Sorting/Filtering, Machine `Worker - Task Type` List & Clickable Worker Profile (`arture-appsite`)**:
   - `GET /api/factories` (list/create factories), `GET /api/technicians` (filterable by `factoryId`, includes session counts), `GET /api/technicians/[id]` (worker profile + sessions + maintenance logs), `GET /api/conversations` (supports `machineId` and/or `workerId`, plus `factoryId`, `taskType`, `sort`).
   - UI updates: factory & worker filter/sort bar; Machine Detail shows **`Worker — Task Type`** session list where clicking opens the full session transcript/tools/RAG log; Workers grid allows clicking any worker card to open their **Worker Profile** showing their work list & clickable full session logs.

4. **Corporation + Factory Tagged VectorDB Ingestion, Startup Filtered Local Pull & 1-Call vs 2-Call AI Memory Routing (Unity + `ConversationalAIOpenSource`)**:
   - `OpenAIConfig` adds real worker/factory/corporation defaults (`CORP-ARTURE-MFG`, `FAC-PUNE-01`, `Asha Mehta`, `+91 90000 00001`, `Maintenance`, `websiteApiBaseUrl`, `websiteIngestKey`, `transcriptSyncIntervalSeconds`).
   - `RagModels` / `RagConfig` / `IVectorStoreProvider` / `IBulkExportProvider` add `RagTenantFilter` (`corporationCode`, `factoryCode`) + `RagIngestionMetadata` (`corporationCode`, `factoryCode`, `tags`, `documentSummary`) + `RagDocumentManifestEntry`.
   - All 4 vector providers (`Qdrant`, `Pinecone` — also fixing its dropped `metadataJson` bug — `Supabase`, `LocalAsset`) store and filter by `corporation_code` & `factory_code`.
   - `RagKnowledgeBaseWindow` + `RagIngestionPipeline` add Corporation, Factory, Tags, and optional Document Summary (auto-excerpted if blank).
   - `RagLocalIndex` (`FileVersion = 2`) & `RagLocalCache` fingerprint by tenant (`corp|factory`), pull ONLY current worker's corp+factory chunks on startup, **delete stale `.bin` cache files on disk when remote returns empty**, and fire `OnCacheReady` + `GetDocumentManifest()`.
   - `ConvoAIMicPermissionStarter` subscribes to manifest updates, injects worker/factory/corp context + loaded manual manifest (`filename`, `tags`, `summary`) + explicit 1-Call vs 2-Call routing rule into `session.update`.

### Repository Boundary & Parity Rules
- **`arture-appsite`**: `d:\ThisPC\Documents\ArtureUnity\arture-appsite`
- **Unity Project**: `d:\ThisPC\Documents\ArtureUnity\Arture-AR-6000.4.0f1` (`Packages/com.convai.openai/` & `Assets/ConvoAI/`)
- **Mirror Package Repo**: `d:\ThisPC\Documents\ArtureUnity\ConversationalAIOpenSource` (`com.convai.openai/` at repo root)
- Every change inside `Arture-AR-6000.4.0f1/Packages/com.convai.openai/` **MUST be mirrored identically** to `ConversationalAIOpenSource/com.convai.openai/`.

### File Inventory
**Modify in `arture-appsite`**:
- `src/lib/schemas.ts`
- `src/lib/repositories.ts`
- `src/lib/demo-machine.ts`
- `src/lib/session.ts`
- `src/lib/ingest.ts`
- `src/lib/machine-access.ts`
- `src/lib/workspace-dashboard.ts`
- `src/lib/conversation-types.ts`
- `src/lib/conversations.ts`
- `scripts/db-indexes.ts`
- `scripts/db-seed.ts`
- `src/app/api/auth/login/route.ts`
- `src/app/api/auth/signup/route.ts`
- `src/app/api/machines/route.ts`
- `src/app/api/technicians/route.ts`
- `src/app/api/technicians/[id]/route.ts`
- `src/app/api/conversations/route.ts`
- `src/app/api/conversations/[id]/route.ts`
- `src/app/api/maintenance/route.ts`
- `src/app/api/dashboard/route.ts`
- `src/app/login/page.tsx`
- `src/client/components/conversation-sessions.tsx`
- `src/client/components/workspace-dashboard.tsx`
- `src/app/workspace/page.tsx`
- `tests/water-pump.test.ts` (leave existing test intact; add new test file)
- `arture-appsite/Memory/00-META-OVERVIEW.md`, `01-VOICE-RELAY-AND-REALTIME-PROTOCOL.md`, `03-NEXTJS-DASHBOARD-API-AND-MONGODB.md`

**Create in `arture-appsite`**:
- `src/lib/tenant-scope.ts`
- `src/app/api/factories/route.ts`
- `src/app/api/conversations/ingest/route.ts`
- `src/client/components/worker-profile.tsx`
- `tests/multi-tenant-ingest.test.ts`

**Modify in `Arture-AR-6000.4.0f1` (and mirror `Packages/com.convai.openai` -> `ConversationalAIOpenSource/com.convai.openai`)**:
- `Packages/com.convai.openai/Runtime/Scripts/OpenAIConfig.cs`
- `Packages/com.convai.openai/Runtime/Scripts/RealtimeConversationManager.cs`
- `Packages/com.convai.openai/Runtime/RAG/Models/RagModels.cs`
- `Packages/com.convai.openai/Runtime/RAG/Models/RagConfig.cs`
- `Packages/com.convai.openai/Runtime/RAG/Core/IVectorStoreProvider.cs`
- `Packages/com.convai.openai/Runtime/RAG/Interfaces/IBulkExportProvider.cs`
- `Packages/com.convai.openai/Runtime/RAG/Providers/LocalAssetVectorProvider.cs`
- `Packages/com.convai.openai/Runtime/RAG/Providers/QdrantVectorProvider.cs`
- `Packages/com.convai.openai/Runtime/RAG/Providers/PineconeVectorProvider.cs`
- `Packages/com.convai.openai/Runtime/RAG/Providers/SupabaseVectorProvider.cs`
- `Packages/com.convai.openai/Runtime/RAG/Providers/RagLocalIndex.cs`
- `Packages/com.convai.openai/Runtime/RAG/RuntimeBridge/RagLocalCache.cs`
- `Packages/com.convai.openai/Runtime/RAG/RuntimeBridge/RagConversationBridge.cs`
- `Packages/com.convai.openai/Editor/RAG/RagIngestionPipeline.cs`
- `Packages/com.convai.openai/Editor/RAG/RagKnowledgeBaseWindow.cs`
- `Assets/ConvoAI/ConvoAIMicPermissionStarter.cs` (Unity app only)
- `Arture-AR-6000.4.0f1/Memory/02-REALTIME-VOICE-AND-AUDIO-PIPELINE.md`, `03-RAG-VECTOR-KNOWLEDGE-ENGINE.md`
- `ConversationalAIOpenSource/Memory/01-REALTIME-VOICE-AND-AUDIO-PIPELINE.md`, `02-RAG-VECTOR-ENGINE-AND-PROVIDERS.md`, `03-EDITOR-INGESTION-AND-ELEVENLABS.md`

**Create in `Arture-AR-6000.4.0f1` (and mirror `.cs` + `.cs.meta` to `ConversationalAIOpenSource/com.convai.openai`)**:
- `Packages/com.convai.openai/Runtime/Scripts/ConversationTranscriptUploader.cs`

---

## B. Preconditions & Environment

1. Verify clean working trees or note any uncommitted work in all 3 directories before starting:
   - `d:\ThisPC\Documents\ArtureUnity\Arture-AR-6000.4.0f1`
   - `d:\ThisPC\Documents\ArtureUnity\ConversationalAIOpenSource`
   - `d:\ThisPC\Documents\ArtureUnity\arture-appsite`
2. Do **NOT** copy, log, or commit real secrets (`sk-...`, `pcsk_...`, `ARTURE_INGEST_KEY`, MongoDB URIs with credentials) in any tracked `.ts`, `.cs`, or `.md` file.
3. For `arture-appsite` serverless ingestion in `.env.local` / Vercel, configure `ARTURE_INGEST_KEY=<your-shared-ingest-secret>`. In Unity Inspector (`Assets/Resources/OpenAIConfig.asset`), populate `websiteApiBaseUrl` and `websiteIngestKey` locally without committing keys in source code.
4. Keep existing invariants intact:
   - `PcmAudioPlayer.IsPlaying` (`audioSource.isPlaying || _clipQueue.Count > 0`)
   - Virtual mic filtering (`ConvoAIMicPermissionStarter`)
   - Do not fire `onUserTranscript` on `.delta` events (only `.completed`)
   - Keep `arture-appsite/tests/water-pump.test.ts` 100% passing without modifying its assertions.

---

## C. Ordered Implementation Plan

Execute sequentially so types and contracts match at every boundary:
- **Phase 1 — `arture-appsite` Multi-Tenant Data Layer, Security & Ingestion API**: Update `schemas.ts`, `ingest.ts`, `demo-machine.ts`, create `tenant-scope.ts`, update `repositories.ts`, `session.ts`, `machine-access.ts`, `conversation-types.ts`, `conversations.ts`, `workspace-dashboard.ts`, `scripts/db-indexes.ts`, `scripts/db-seed.ts`, all API routes, and create `/api/factories` + `/api/conversations/ingest`.
- **Phase 2 — `arture-appsite` Corporate Owner Login, Filter/Sort UI, Machine `Worker - Task Type` & Worker Profile UI**: Update `login/page.tsx`, `workspace-dashboard.tsx`, `conversation-sessions.tsx`, create `worker-profile.tsx`, update `workspace/page.tsx`.
- **Phase 3 — `arture-appsite` Automated Verification**: Add `tests/multi-tenant-ingest.test.ts` and run `npm run typecheck`, `npm run lint`, and `npm test`.
- **Phase 4 — Unity `com.convai.openai` Multi-Tenant Config, RAG Filtering & Providers**: Update `OpenAIConfig.cs`, `RagModels.cs`, `RagConfig.cs`, `IVectorStoreProvider.cs`, `IBulkExportProvider.cs`, all 4 providers (`LocalAsset`, `Qdrant`, `Pinecone`, `Supabase`), `RagLocalIndex.cs`, `RagLocalCache.cs`, `RagConversationBridge.cs`, `RagIngestionPipeline.cs`, `RagKnowledgeBaseWindow.cs`.
- **Phase 5 — Unity Serverless Transcript Sync & 1-Call / 2-Call AI Memory Manifest**: Update `RealtimeConversationManager.cs`, create `ConversationTranscriptUploader.cs`, update `ConvoAIMicPermissionStarter.cs`. Build `dotnet build "./com.convai.openai.csproj" --no-restore -v minimal`.
- **Phase 6 — Sibling Repo Parity, Memory Updates & Final Verification**: Copy modified/added `Packages/com.convai.openai/*` to `ConversationalAIOpenSource/com.convai.openai/`, verify parity, and update `./Memory/0X-*.md` in all 3 repos following each repo's anti-staleness rule.

---

## D. Step-by-Step Code Edits

### PHASE 1: `arture-appsite` Backend & Multi-Tenant API

#### Step 1.1 — Update `d:\ThisPC\Documents\ArtureUnity\arture-appsite\src\lib\schemas.ts`
Replace the entire file content (lines 1–22):

Target:
```ts
import { z } from "zod";

export const roles = ["admin", "technician"] as const;
export const machineStatuses = ["operational", "service_due", "offline"] as const;

const text = (max: number) => z.string().trim().min(1).max(max);
export const loginSchema = z.object({ email: z.string().trim().email().max(254).toLowerCase(), password: z.string().min(12).max(200) });
export const signupSchema = loginSchema.extend({ name: text(120).min(2) });
export const machineSchema = z.object({ assetCode: text(40).regex(/^ATR-[A-Z0-9-]+$/i), name: text(120), model: text(120), location: text(120), status: z.enum(machineStatuses) });
export const technicianSchema = z.object({ name: text(120), specialty: text(120), phone: text(40), active: z.boolean().default(true) });
export const maintenanceSchema = z.object({ machineId: z.string().regex(/^[a-f\d]{24}$/i), technicianId: z.string().regex(/^[a-f\d]{24}$/i), serviceDate: z.coerce.date(), minutesSpent: z.number().int().min(1).max(1_440), notes: text(4_000) });
export const documentSchema = z.object({ machineId: z.string().regex(/^[a-f\d]{24}$/i), originalName: text(255), mimeType: z.enum(["application/pdf", "image/png", "image/jpeg"]), size: z.number().int().positive() });
export const workerLookupSchema = z.object({ phone: z.string().trim().min(7).max(40) });
export const workEventSchema = z.object({
  phone: z.string().trim().min(7).max(40),
  systemId: z.string().regex(/^[a-f\d]{24}$/i).optional(),
  assetCode: text(40).regex(/^ATR-[A-Z0-9-]+$/i).optional(),
  task: text(500),
  details: z.string().trim().max(4_000).optional(),
  completedAt: z.coerce.date().optional(),
  minutesSpent: z.coerce.number().int().min(1).max(1_440).default(1),
}).refine((event) => event.systemId || event.assetCode, { message: "Provide systemId or assetCode.", path: ["systemId"] });
```

Replacement:
```ts
import { z } from "zod";

export const roles = ["admin", "corporate_owner", "technician"] as const;
export const machineStatuses = ["operational", "service_due", "offline"] as const;
export const taskTypes = ["Education", "Maintenance", "Operation", "Inspection", "Troubleshooting", "General"] as const;
export type ArtureTaskType = (typeof taskTypes)[number];

const text = (max: number) => z.string().trim().min(1).max(max);
const objectIdOpt = z.string().regex(/^[a-f\d]{24}$/i).optional();
const codeSchema = z.string().trim().min(2).max(64).regex(/^[A-Z0-9_-]+$/i, "Use letters, numbers, dashes, or underscores.").transform((s) => s.toUpperCase());

export const loginSchema = z.object({ email: z.string().trim().email().max(254).toLowerCase(), password: z.string().min(12).max(200) });
export const signupSchema = loginSchema.extend({
  name: text(120).min(2),
  role: z.enum(["corporate_owner", "technician"]).optional().default("technician"),
  corporationCode: codeSchema.optional(),
  corporationName: text(120).optional(),
});
export const factorySchema = z.object({
  code: codeSchema,
  name: text(120),
  location: text(120),
  corporationId: objectIdOpt,
  corporationCode: codeSchema.optional(),
});
export const machineSchema = z.object({
  assetCode: text(40).regex(/^ATR-[A-Z0-9-]+$/i),
  name: text(120),
  model: text(120),
  location: text(120),
  status: z.enum(machineStatuses),
  factoryId: objectIdOpt,
  factoryCode: codeSchema.optional(),
});
export const technicianSchema = z.object({
  name: text(120),
  specialty: text(120),
  phone: text(40),
  active: z.boolean().default(true),
  factoryId: objectIdOpt,
  factoryCode: codeSchema.optional(),
});
export const maintenanceSchema = z.object({
  machineId: z.string().regex(/^[a-f\d]{24}$/i),
  technicianId: z.string().regex(/^[a-f\d]{24}$/i),
  serviceDate: z.coerce.date(),
  minutesSpent: z.number().int().min(1).max(1_440),
  notes: text(4_000),
  taskType: z.enum(taskTypes).optional().default("Maintenance"),
});
export const documentSchema = z.object({ machineId: z.string().regex(/^[a-f\d]{24}$/i), originalName: text(255), mimeType: z.enum(["application/pdf", "image/png", "image/jpeg"]), size: z.number().int().positive() });
export const workerLookupSchema = z.object({ phone: z.string().trim().min(7).max(40) });
export const workEventSchema = z.object({
  phone: z.string().trim().min(7).max(40),
  systemId: objectIdOpt,
  assetCode: text(40).regex(/^ATR-[A-Z0-9-]+$/i).optional(),
  task: text(500),
  taskType: z.enum(taskTypes).optional().default("Maintenance"),
  details: z.string().trim().max(4_000).optional(),
  completedAt: z.coerce.date().optional(),
  minutesSpent: z.coerce.number().int().min(1).max(1_440).default(1),
}).refine((event) => event.systemId || event.assetCode, { message: "Provide systemId or assetCode.", path: ["systemId"] });

export const conversationEventIngestSchema = z.object({
  eventKey: text(120),
  sequence: z.number().int().min(1).max(100_000),
  kind: z.enum(["transcript", "tool", "notice", "knowledge"]),
  occurredAt: z.coerce.date(),
  updatedAt: z.coerce.date().optional(),
  status: text(40),
  role: z.enum(["user", "assistant"]).optional(),
  text: z.string().max(24_000).optional(),
  name: z.string().max(120).optional(),
  callId: z.string().max(120).optional(),
  arguments: z.unknown().optional(),
  result: z.unknown().optional(),
  responseId: z.string().max(120).optional(),
  component: z.string().max(120).optional(),
  code: z.string().max(80).optional(),
  query: z.string().max(2_000).optional(),
  mode: z.string().max(60).optional(),
  backend: z.string().max(60).optional(),
  durationMs: z.number().min(0).max(600_000).optional(),
  sources: z.array(z.unknown()).max(20).optional(),
});

export const conversationIngestSchema = z.object({
  conversationId: z.string().regex(/^[a-f\d]{8}-[a-f\d]{4}-[a-f\d]{4}-[a-f\d]{4}-[a-f\d]{12}$/i),
  assetCode: text(40).regex(/^ATR-[A-Z0-9-]+$/i),
  model: z.string().trim().max(120).default("gpt-realtime-2.1-mini"),
  status: z.enum(["connecting", "active", "completed", "disconnected", "failed"]).default("active"),
  startedAt: z.coerce.date(),
  lastSeenAt: z.coerce.date().optional(),
  endedAt: z.coerce.date().nullable().optional(),
  endReason: z.string().trim().max(120).nullable().optional(),
  corporationCode: codeSchema.optional(),
  factoryCode: codeSchema.optional(),
  workerPhone: z.string().trim().max(40).optional(),
  workerName: z.string().trim().max(120).optional(),
  taskType: z.enum(taskTypes).optional().default("Maintenance"),
  events: z.array(conversationEventIngestSchema).max(500).default([]),
});
```

---

#### Step 1.2 — Update `d:\ThisPC\Documents\ArtureUnity\arture-appsite\src\lib\ingest.ts`
Make `requireIngestKey` fail-closed unless `ARTURE_INGEST_KEY` is configured and matched (preserving `tests/water-pump.test.ts` which never calls unauthenticated ingest routes):

Target:
```ts
import { ApiError } from "./api";

export function requireIngestKey(request: Request) {
  const configuredKey = process.env.ARTURE_INGEST_KEY;
  if (configuredKey && request.headers.get("x-arture-ingest-key") !== configuredKey) {
    throw new ApiError(401, "Invalid ingest key.");
  }
}
```

Replacement:
```ts
import { ApiError } from "./api";

export function requireIngestKey(request: Request) {
  const configuredKey = process.env.ARTURE_INGEST_KEY?.trim();
  if (!configuredKey) {
    throw new ApiError(503, "Ingest key is not configured on the server.");
  }
  if (request.headers.get("x-arture-ingest-key") !== configuredKey) {
    throw new ApiError(401, "Invalid ingest key.");
  }
}
```

---

#### Step 1.3 — Update `d:\ThisPC\Documents\ArtureUnity\arture-appsite\src\lib\demo-machine.ts`
Safely limit pump-demo restriction to actual demo users (`demoAdminEmail`, `demoGuestEmail`, or `user.demoAccount === true`) so corporate owners and real admins can see and manage multi-factory fleets while `tests/water-pump.test.ts` continues passing identically:

Target:
```ts
export function isPumpDemo(_user?: { email?: string; demoAccount?: boolean }) {
  return true;
}

export function visibleMachineFilter(_user?: { email?: string }) {
  return { assetCode: waterPump.assetCode };
}
```

Replacement:
```ts
export function isPumpDemo(user?: { email?: string; demoAccount?: boolean; role?: string }) {
  if (!user) return false;
  if (user.demoAccount === true) return true;
  const email = user.email?.toLowerCase();
  if (email === demoAdminEmail || email === demoGuestEmail) return true;
  return false;
}

export function visibleMachineFilter(user?: { email?: string; demoAccount?: boolean; role?: string; corporationId?: string }) {
  if (isPumpDemo(user)) return { assetCode: waterPump.assetCode };
  if (user?.corporationId && /^[a-f\d]{24}$/i.test(user.corporationId)) {
    return { corporationCode: undefined } as Record<string, unknown>;
  }
  return {};
}
```
*(Wait: let's remove that unused `{ corporationCode: undefined }` placeholder — we handle ObjectId filtering cleanly in `tenant-scope.ts`! Replace cleanly as below)*:

Replacement (USE THIS EXACT BLOCK):
```ts
export function isPumpDemo(user?: { email?: string; demoAccount?: boolean; role?: string }) {
  if (!user) return false;
  if (user.demoAccount === true) return true;
  const email = user.email?.toLowerCase();
  return email === demoAdminEmail || email === demoGuestEmail;
}

export function visibleMachineFilter(user?: { email?: string; demoAccount?: boolean; role?: string }) {
  if (isPumpDemo(user)) return { assetCode: waterPump.assetCode };
  return {};
}
```

---

#### Step 1.4 — Create `d:\ThisPC\Documents\ArtureUnity\arture-appsite\src\lib\tenant-scope.ts`
Write this new shared helper module for corporation/factory seeding and role-based filtering:

```ts
import { type Db, ObjectId } from "mongodb";
import { isPumpDemo, waterPump } from "./demo-machine";

export type ScopedUser = {
  id?: string;
  email?: string;
  role?: string;
  demoAccount?: boolean;
  corporationId?: string;
  corporationCode?: string;
  corporationName?: string;
};

export const defaultCorporation = {
  code: "CORP-ARTURE-MFG",
  name: "Arture Precision Manufacturing",
};

export const defaultFactory = {
  code: "FAC-PUNE-01",
  name: "Pune Pump Plant 01",
  location: "Pune, IN",
};

export function isPrivilegedManager(role?: string) {
  return role === "admin" || role === "corporate_owner";
}

export function machineScopeForUser(user?: ScopedUser, factoryId?: string) {
  if (isPumpDemo(user)) {
    return { assetCode: waterPump.assetCode };
  }
  const filter: Record<string, unknown> = {};
  if (user?.corporationId && ObjectId.isValid(user.corporationId)) {
    filter.corporationId = new ObjectId(user.corporationId);
  }
  if (factoryId && ObjectId.isValid(factoryId)) {
    filter.factoryId = new ObjectId(factoryId);
  }
  return filter;
}

export function technicianScopeForUser(user?: ScopedUser, factoryId?: string) {
  const filter: Record<string, unknown> = {};
  if (!isPumpDemo(user) && user?.corporationId && ObjectId.isValid(user.corporationId)) {
    filter.corporationId = new ObjectId(user.corporationId);
  }
  if (factoryId && ObjectId.isValid(factoryId)) {
    filter.factoryId = new ObjectId(factoryId);
  }
  return filter;
}

export async function ensureDefaultCorpAndFactory(db: Db) {
  const now = new Date();
  const corps = db.collection("arture_corporations");
  await corps.updateOne(
    { code: defaultCorporation.code },
    { $setOnInsert: { ...defaultCorporation, createdAt: now, updatedAt: now } },
    { upsert: true }
  );
  const corp = await corps.findOne({ code: defaultCorporation.code });
  if (!corp) throw new Error("Failed to initialize default corporation.");

  const facts = db.collection("arture_factories");
  await facts.updateOne(
    { corporationId: corp._id, code: defaultFactory.code },
    { $setOnInsert: { ...defaultFactory, corporationId: corp._id, corporationCode: corp.code, corporationName: corp.name, createdAt: now, updatedAt: now } },
    { upsert: true }
  );
  const factory = await facts.findOne({ corporationId: corp._id, code: defaultFactory.code });
  if (!factory) throw new Error("Failed to initialize default factory.");

  // Backfill default factory/corporation onto demo pump & default technicians only when unowned
  await Promise.all([
    db.collection("arture_machines").updateMany(
      { corporationId: { $exists: false } },
      { $set: { corporationId: corp._id, corporationCode: corp.code, factoryId: factory._id, factoryCode: factory.code, factoryName: factory.name } }
    ),
    db.collection("arture_technicians").updateMany(
      { corporationId: { $exists: false } },
      { $set: { corporationId: corp._id, corporationCode: corp.code, factoryId: factory._id, factoryCode: factory.code, factoryName: factory.name } }
    ),
  ]);

  return { corp, factory };
}
```

---

#### Step 1.5 — Update `d:\ThisPC\Documents\ArtureUnity\arture-appsite\src\lib\repositories.ts`
Replace the entire file content (lines 1–101) to add `corporations`, `factories`, and multi-tenant fields on `machines`, `technicians`, `maintenanceLogs`, and `users`:

Target (entire file `src/lib/repositories.ts`, lines 1–101):
```ts
import { Collection, ObjectId } from "mongodb";
import { getArtureDb } from "@/lib/db";
import { machineSchema, maintenanceSchema, technicianSchema } from "@/lib/schemas";
import { phoneIdentity } from "@/lib/phone";
import { waterPump } from "./demo-machine";
import { artureDemoTechnicians } from "./sample-data";
import type { KnowledgeState } from "./knowledge";

export type ArtureRole = "admin" | "technician";
export type ArtureUser = { _id?: ObjectId; email: string; name: string; passwordHash: string; role: ArtureRole; demoAccount?: boolean; createdAt: Date; updatedAt: Date };
export type ArtureSession = { _id?: ObjectId; tokenHash: string; userId: ObjectId; expiresAt: Date; createdAt: Date };
export type ArtureMachine = { _id?: ObjectId; assetCode: string; name: string; model: string; location: string; status: "operational" | "service_due" | "offline"; archivedAt: Date | null; createdAt: Date; updatedAt: Date; seedKey?: string };
export type ArtureTechnician = { _id?: ObjectId; name: string; specialty: string; phone: string; active: boolean; createdAt: Date; updatedAt: Date; seedKey?: string };
export type ArtureMaintenanceLog = { _id?: ObjectId; machineId: ObjectId; technicianId: ObjectId; technicianName: string; serviceDate: Date; minutesSpent: number; notes: string; createdAt: Date; seedKey?: string; archivedAt?: Date | null };
export type ArtureDocumentRecord = { _id?: ObjectId; machineId: ObjectId; gridFsFileId: ObjectId; originalName: string; mimeType: string; size: number; uploadedBy: ObjectId; createdAt: Date; knowledge?: KnowledgeState };
export type ArtureActivity = { _id?: ObjectId; actorId: ObjectId | null; action: string; entityType: string; entityId: ObjectId | null; createdAt: Date };

type CollectionMap = { users: ArtureUser; sessions: ArtureSession; machines: ArtureMachine; technicians: ArtureTechnician; logs: ArtureMaintenanceLog; documents: ArtureDocumentRecord; activity: ArtureActivity };
const names: Record<keyof CollectionMap, `arture_${string}`> = { users: "arture_users", sessions: "arture_sessions", machines: "arture_machines", technicians: "arture_technicians", logs: "arture_maintenance_logs", documents: "arture_document_records", activity: "arture_activity_events" };

async function collection<K extends keyof CollectionMap>(key: K): Promise<Collection<CollectionMap[K]>> {
  if (!names[key].startsWith("arture_")) throw new Error("Refusing collection outside Arture namespace.");
  return (await getArtureDb()).collection<CollectionMap[K]>(names[key]);
}

export const users = {
  async byEmail(email: string) { return (await collection("users")).findOne({ email: email.toLowerCase() }); },
  async byId(id: ObjectId) { return (await collection("users")).findOne({ _id: id }); },
  async create(user: Omit<ArtureUser, "_id" | "createdAt" | "updatedAt">) { const now = new Date(); return (await collection("users")).insertOne({ ...user, createdAt: now, updatedAt: now }); },
};
export const sessions = {
  async create(session: Omit<ArtureSession, "_id" | "createdAt">) { return (await collection("sessions")).insertOne({ ...session, createdAt: new Date() }); },
  async byTokenHash(tokenHash: string) { return (await collection("sessions")).findOne({ tokenHash, expiresAt: { $gt: new Date() } }); },
  async remove(tokenHash: string) { return (await collection("sessions")).deleteOne({ tokenHash }); },
};
export const machines = {
  async list(filter: { assetCode?: string } = {}) {
    const col = await collection("machines");
    const existing = await col.findOne({ assetCode: waterPump.assetCode, archivedAt: null });
    if (!existing) {
      const now = new Date();
      await col.updateOne(
        { assetCode: waterPump.assetCode },
        { $setOnInsert: { ...waterPump, seedKey: "arture-demo-water-pump-v1", archivedAt: null, createdAt: now, updatedAt: now } },
        { upsert: true }
      );
    }
    return col.find({ ...filter, archivedAt: null }).sort({ createdAt: -1 }).limit(100).toArray();
  },
  async byId(id: string) {
    const col = await collection("machines");
    let record = await col.findOne({ _id: new ObjectId(id), archivedAt: null });
    if (!record) {
      const pump = await col.findOne({ assetCode: waterPump.assetCode, archivedAt: null });
      if (pump && pump._id.toHexString() === id) record = pump;
    }
    return record;
  },
  async byAssetCode(assetCode: string) {
    const col = await collection("machines");
    let record = await col.findOne({ assetCode: { $regex: `^${assetCode.replace(/[.*+?^${}()|[\]\\]/g, "\\$&")}$`, $options: "i" }, archivedAt: null });
    if (!record && assetCode.toUpperCase() === waterPump.assetCode) {
      const now = new Date();
      await col.updateOne(
        { assetCode: waterPump.assetCode },
        { $setOnInsert: { ...waterPump, seedKey: "arture-demo-water-pump-v1", archivedAt: null, createdAt: now, updatedAt: now } },
        { upsert: true }
      );
      record = await col.findOne({ assetCode: waterPump.assetCode, archivedAt: null });
    }
    return record;
  },
  async create(input: unknown) { const data = machineSchema.parse(input); const now = new Date(); return (await collection("machines")).insertOne({ ...data, archivedAt: null, createdAt: now, updatedAt: now }); },
  async update(id: string, input: unknown) { const data = machineSchema.parse(input); return (await collection("machines")).findOneAndUpdate({ _id: new ObjectId(id), archivedAt: null }, { $set: { ...data, updatedAt: new Date() } }, { returnDocument: "after" }); },
  async archive(id: string) { return (await collection("machines")).updateOne({ _id: new ObjectId(id), archivedAt: null }, { $set: { archivedAt: new Date(), updatedAt: new Date() } }); },
};
export const technicians = {
  async list() {
    const col = await collection("technicians");
    const list = await col.find({}).sort({ active: -1, name: 1 }).limit(100).toArray();
    if (list.length === 0) {
      const now = new Date();
      for (const worker of artureDemoTechnicians) {
        await col.updateOne({ name: worker.name }, { $setOnInsert: { ...worker, createdAt: now, updatedAt: now } }, { upsert: true });
      }
      return col.find({}).sort({ active: -1, name: 1 }).limit(100).toArray();
    }
    return list;
  },
  async byId(id: string) { return (await collection("technicians")).findOne({ _id: new ObjectId(id) }); },
  async matchesByPhone(phone: string) { const identity = phoneIdentity(phone); return (await collection("technicians")).find({}).limit(500).toArray().then((workers) => workers.filter((worker) => phoneIdentity(worker.phone) === identity)); },
  async create(input: unknown) { const data = technicianSchema.parse(input); const now = new Date(); return (await collection("technicians")).insertOne({ ...data, createdAt: now, updatedAt: now }); },
  async update(id: string, input: unknown) { const data = technicianSchema.parse(input); return (await collection("technicians")).findOneAndUpdate({ _id: new ObjectId(id) }, { $set: { ...data, updatedAt: new Date() } }, { returnDocument: "after" }); },
};
export const maintenanceLogs = {
  async list(machineId?: string) { return (await collection("logs")).find({ archivedAt: null, ...(machineId ? { machineId: new ObjectId(machineId) } : {}) }).sort({ serviceDate: -1 }).limit(100).toArray(); },
  async create(input: unknown, technicianName: string) { const data = maintenanceSchema.parse(input); return (await collection("logs")).insertOne({ ...data, machineId: new ObjectId(data.machineId), technicianId: new ObjectId(data.technicianId), technicianName, createdAt: new Date() }); },
};
export const documents = { async list(machineId?: string) { return (await collection("documents")).find(machineId ? { machineId: new ObjectId(machineId) } : {}).sort({ createdAt: -1 }).limit(100).toArray(); }, async byId(id: string) { return (await collection("documents")).findOne({ _id: new ObjectId(id) }); }, async create(record: Omit<ArtureDocumentRecord, "_id" | "createdAt">) { return (await collection("documents")).insertOne({ ...record, createdAt: new Date() }); }, async remove(id: string) { return (await collection("documents")).deleteOne({ _id: new ObjectId(id) }); } };
export const activity = { async list() { return (await collection("activity")).find({}).sort({ createdAt: -1 }).limit(30).toArray(); }, async record(event: Omit<ArtureActivity, "_id" | "createdAt">) { return (await collection("activity")).insertOne({ ...event, createdAt: new Date() }); } };
export { names as artureCollectionNames };
```

Replacement:
```ts
import { Collection, ObjectId } from "mongodb";
import { getArtureDb } from "@/lib/db";
import { type ArtureTaskType, factorySchema, machineSchema, maintenanceSchema, technicianSchema } from "@/lib/schemas";
import { phoneIdentity } from "@/lib/phone";
import { waterPump } from "./demo-machine";
import { artureDemoTechnicians } from "./sample-data";
import type { KnowledgeState } from "./knowledge";

export type ArtureRole = "admin" | "corporate_owner" | "technician";
export type ArtureCorporation = { _id?: ObjectId; code: string; name: string; createdAt: Date; updatedAt: Date };
export type ArtureFactory = { _id?: ObjectId; corporationId: ObjectId; corporationCode: string; corporationName?: string; code: string; name: string; location: string; createdAt: Date; updatedAt: Date };
export type ArtureUser = { _id?: ObjectId; email: string; name: string; passwordHash: string; role: ArtureRole; corporationId?: ObjectId; corporationCode?: string; corporationName?: string; demoAccount?: boolean; createdAt: Date; updatedAt: Date };
export type ArtureSession = { _id?: ObjectId; tokenHash: string; userId: ObjectId; expiresAt: Date; createdAt: Date };
export type ArtureMachine = { _id?: ObjectId; assetCode: string; name: string; model: string; location: string; status: "operational" | "service_due" | "offline"; corporationId?: ObjectId; corporationCode?: string; factoryId?: ObjectId; factoryCode?: string; factoryName?: string; archivedAt: Date | null; createdAt: Date; updatedAt: Date; seedKey?: string };
export type ArtureTechnician = { _id?: ObjectId; name: string; specialty: string; phone: string; active: boolean; corporationId?: ObjectId; corporationCode?: string; factoryId?: ObjectId; factoryCode?: string; factoryName?: string; createdAt: Date; updatedAt: Date; seedKey?: string };
export type ArtureMaintenanceLog = { _id?: ObjectId; machineId: ObjectId; technicianId: ObjectId; technicianName: string; taskType?: ArtureTaskType; corporationId?: ObjectId; factoryId?: ObjectId; serviceDate: Date; minutesSpent: number; notes: string; createdAt: Date; seedKey?: string; archivedAt?: Date | null };
export type ArtureDocumentRecord = { _id?: ObjectId; machineId: ObjectId; gridFsFileId: ObjectId; originalName: string; mimeType: string; size: number; uploadedBy: ObjectId; createdAt: Date; knowledge?: KnowledgeState };
export type ArtureActivity = { _id?: ObjectId; actorId: ObjectId | null; action: string; entityType: string; entityId: ObjectId | null; createdAt: Date };

type CollectionMap = {
  corporations: ArtureCorporation;
  factories: ArtureFactory;
  users: ArtureUser;
  sessions: ArtureSession;
  machines: ArtureMachine;
  technicians: ArtureTechnician;
  logs: ArtureMaintenanceLog;
  documents: ArtureDocumentRecord;
  activity: ArtureActivity;
};
const names: Record<keyof CollectionMap, `arture_${string}`> = {
  corporations: "arture_corporations",
  factories: "arture_factories",
  users: "arture_users",
  sessions: "arture_sessions",
  machines: "arture_machines",
  technicians: "arture_technicians",
  logs: "arture_maintenance_logs",
  documents: "arture_document_records",
  activity: "arture_activity_events",
};

async function collection<K extends keyof CollectionMap>(key: K): Promise<Collection<CollectionMap[K]>> {
  if (!names[key].startsWith("arture_")) throw new Error("Refusing collection outside Arture namespace.");
  return (await getArtureDb()).collection<CollectionMap[K]>(names[key]);
}

export const corporations = {
  async byCode(code: string) {
    return (await collection("corporations")).findOne({ code: code.trim().toUpperCase() });
  },
  async byId(id: ObjectId) {
    return (await collection("corporations")).findOne({ _id: id });
  },
  async upsertByCode(code: string, name: string) {
    const cleanCode = code.trim().toUpperCase();
    const now = new Date();
    const col = await collection("corporations");
    await col.updateOne(
      { code: cleanCode },
      { $setOnInsert: { code: cleanCode, name: name.trim(), createdAt: now, updatedAt: now } },
      { upsert: true }
    );
    return (await col.findOne({ code: cleanCode }))!;
  },
};

export const factories = {
  async list(filter: Record<string, unknown> = {}) {
    return (await collection("factories")).find(filter).sort({ name: 1 }).limit(200).toArray();
  },
  async byId(id: string) {
    return (await collection("factories")).findOne({ _id: new ObjectId(id) });
  },
  async byCode(code: string, corporationId?: ObjectId) {
    const query: Record<string, unknown> = { code: code.trim().toUpperCase() };
    if (corporationId) query.corporationId = corporationId;
    return (await collection("factories")).findOne(query);
  },
  async create(input: unknown, corporation: ArtureCorporation) {
    const data = factorySchema.parse(input);
    const now = new Date();
    return (await collection("factories")).insertOne({
      code: data.code,
      name: data.name,
      location: data.location,
      corporationId: corporation._id!,
      corporationCode: corporation.code,
      corporationName: corporation.name,
      createdAt: now,
      updatedAt: now,
    });
  },
};

export const users = {
  async byEmail(email: string) { return (await collection("users")).findOne({ email: email.toLowerCase() }); },
  async byId(id: ObjectId) { return (await collection("users")).findOne({ _id: id }); },
  async create(user: Omit<ArtureUser, "_id" | "createdAt" | "updatedAt">) { const now = new Date(); return (await collection("users")).insertOne({ ...user, createdAt: now, updatedAt: now }); },
};

export const sessions = {
  async create(session: Omit<ArtureSession, "_id" | "createdAt">) { return (await collection("sessions")).insertOne({ ...session, createdAt: new Date() }); },
  async byTokenHash(tokenHash: string) { return (await collection("sessions")).findOne({ tokenHash, expiresAt: { $gt: new Date() } }); },
  async remove(tokenHash: string) { return (await collection("sessions")).deleteOne({ tokenHash }); },
};

export const machines = {
  async list(filter: Record<string, unknown> = {}) {
    const col = await collection("machines");
    const existing = await col.findOne({ assetCode: waterPump.assetCode, archivedAt: null });
    if (!existing && !filter.corporationId && !filter.factoryId) {
      const now = new Date();
      await col.updateOne(
        { assetCode: waterPump.assetCode },
        { $setOnInsert: { ...waterPump, seedKey: "arture-demo-water-pump-v1", archivedAt: null, createdAt: now, updatedAt: now } },
        { upsert: true }
      );
    }
    return col.find({ ...filter, archivedAt: null }).sort({ createdAt: -1 }).limit(100).toArray();
  },
  async byId(id: string) {
    const col = await collection("machines");
    let record = await col.findOne({ _id: new ObjectId(id), archivedAt: null });
    if (!record) {
      const pump = await col.findOne({ assetCode: waterPump.assetCode, archivedAt: null });
      if (pump && pump._id.toHexString() === id) record = pump;
    }
    return record;
  },
  async byAssetCode(assetCode: string) {
    const col = await collection("machines");
    let record = await col.findOne({ assetCode: { $regex: `^${assetCode.replace(/[.*+?^${}()|[\]\\]/g, "\\$&")}$`, $options: "i" }, archivedAt: null });
    if (!record && assetCode.toUpperCase() === waterPump.assetCode) {
      const now = new Date();
      await col.updateOne(
        { assetCode: waterPump.assetCode },
        { $setOnInsert: { ...waterPump, seedKey: "arture-demo-water-pump-v1", archivedAt: null, createdAt: now, updatedAt: now } },
        { upsert: true }
      );
      record = await col.findOne({ assetCode: waterPump.assetCode, archivedAt: null });
    }
    return record;
  },
  async create(input: unknown, tenant?: { corporationId?: ObjectId; corporationCode?: string; factoryId?: ObjectId; factoryCode?: string; factoryName?: string }) {
    const data = machineSchema.parse(input);
    const now = new Date();
    const { factoryId: _fid, factoryCode: _fc, ...rest } = data;
    return (await collection("machines")).insertOne({ ...rest, ...tenant, archivedAt: null, createdAt: now, updatedAt: now });
  },
  async update(id: string, input: unknown, tenant?: { corporationId?: ObjectId; corporationCode?: string; factoryId?: ObjectId; factoryCode?: string; factoryName?: string }) {
    const data = machineSchema.parse(input);
    const { factoryId: _fid, factoryCode: _fc, ...rest } = data;
    return (await collection("machines")).findOneAndUpdate({ _id: new ObjectId(id), archivedAt: null }, { $set: { ...rest, ...tenant, updatedAt: new Date() } }, { returnDocument: "after" });
  },
  async archive(id: string) { return (await collection("machines")).updateOne({ _id: new ObjectId(id), archivedAt: null }, { $set: { archivedAt: new Date(), updatedAt: new Date() } }); },
};

export const technicians = {
  async list(filter: Record<string, unknown> = {}) {
    const col = await collection("technicians");
    const total = await col.countDocuments({});
    if (total === 0) {
      const now = new Date();
      for (const worker of artureDemoTechnicians) {
        await col.updateOne({ name: worker.name }, { $setOnInsert: { ...worker, createdAt: now, updatedAt: now } }, { upsert: true });
      }
    }
    return col.find(filter).sort({ active: -1, name: 1 }).limit(200).toArray();
  },
  async byId(id: string) { return (await collection("technicians")).findOne({ _id: new ObjectId(id) }); },
  async matchesByPhone(phone: string) { const identity = phoneIdentity(phone); return (await collection("technicians")).find({}).limit(500).toArray().then((workers) => workers.filter((worker) => phoneIdentity(worker.phone) === identity)); },
  async create(input: unknown, tenant?: { corporationId?: ObjectId; corporationCode?: string; factoryId?: ObjectId; factoryCode?: string; factoryName?: string }) {
    const data = technicianSchema.parse(input);
    const now = new Date();
    const { factoryId: _fid, factoryCode: _fc, ...rest } = data;
    return (await collection("technicians")).insertOne({ ...rest, ...tenant, createdAt: now, updatedAt: now });
  },
  async update(id: string, input: unknown, tenant?: { corporationId?: ObjectId; corporationCode?: string; factoryId?: ObjectId; factoryCode?: string; factoryName?: string }) {
    const data = technicianSchema.parse(input);
    const { factoryId: _fid, factoryCode: _fc, ...rest } = data;
    return (await collection("technicians")).findOneAndUpdate({ _id: new ObjectId(id) }, { $set: { ...rest, ...tenant, updatedAt: new Date() } }, { returnDocument: "after" });
  },
};

export const maintenanceLogs = {
  async list(filterOrMachineId?: string | { machineId?: string; technicianId?: string }) {
    const query: Record<string, unknown> = { archivedAt: null };
    if (typeof filterOrMachineId === "string" && filterOrMachineId) {
      query.machineId = new ObjectId(filterOrMachineId);
    } else if (filterOrMachineId && typeof filterOrMachineId === "object") {
      if (filterOrMachineId.machineId) query.machineId = new ObjectId(filterOrMachineId.machineId);
      if (filterOrMachineId.technicianId) query.technicianId = new ObjectId(filterOrMachineId.technicianId);
    }
    return (await collection("logs")).find(query).sort({ serviceDate: -1 }).limit(100).toArray();
  },
  async create(input: unknown, technicianName: string, tenant?: { corporationId?: ObjectId; factoryId?: ObjectId }) {
    const data = maintenanceSchema.parse(input);
    return (await collection("logs")).insertOne({
      ...data,
      machineId: new ObjectId(data.machineId),
      technicianId: new ObjectId(data.technicianId),
      technicianName,
      taskType: data.taskType ?? "Maintenance",
      ...(tenant ?? {}),
      createdAt: new Date(),
    });
  },
};

export const documents = { async list(machineId?: string) { return (await collection("documents")).find(machineId ? { machineId: new ObjectId(machineId) } : {}).sort({ createdAt: -1 }).limit(100).toArray(); }, async byId(id: string) { return (await collection("documents")).findOne({ _id: new ObjectId(id) }); }, async create(record: Omit<ArtureDocumentRecord, "_id" | "createdAt">) { return (await collection("documents")).insertOne({ ...record, createdAt: new Date() }); }, async remove(id: string) { return (await collection("documents")).deleteOne({ _id: new ObjectId(id) }); } };
export const activity = { async list() { return (await collection("activity")).find({}).sort({ createdAt: -1 }).limit(30).toArray(); }, async record(event: Omit<ArtureActivity, "_id" | "createdAt">) { return (await collection("activity")).insertOne({ ...event, createdAt: new Date() }); } };
export { names as artureCollectionNames };
```

---

#### Step 1.6 — Update `d:\ThisPC\Documents\ArtureUnity\arture-appsite\src\lib\session.ts` & `src\lib\machine-access.ts`

In `src/lib/session.ts` (lines 30–37):

Target:
```ts
export async function getCurrentUser() {
  const token = (await cookies()).get(SESSION_COOKIE)?.value;
  if (!token) return null;
  const session = await sessions.byTokenHash(tokenHash(token));
  if (!session) return null;
  const user = await users.byId(session.userId);
  return user ? { id: user._id!.toHexString(), email: user.email, name: user.name, role: user.role, demoAccount: user.demoAccount === true } : null;
}
```

Replacement:
```ts
export async function getCurrentUser() {
  const token = (await cookies()).get(SESSION_COOKIE)?.value;
  if (!token) return null;
  const session = await sessions.byTokenHash(tokenHash(token));
  if (!session) return null;
  const user = await users.byId(session.userId);
  return user
    ? {
        id: user._id!.toHexString(),
        email: user.email,
        name: user.name,
        role: user.role,
        demoAccount: user.demoAccount === true,
        corporationId: user.corporationId?.toHexString(),
        corporationCode: user.corporationCode,
        corporationName: user.corporationName,
      }
    : null;
}
```

In `src/lib/machine-access.ts` (lines 1–11):

Target:
```ts
import { ApiError, requireId } from "./api";
import { machines } from "./repositories";
import { isPumpDemo, waterPump } from "./demo-machine";

export async function requireMachineAccess(user: { email?: string }, id: string) {
  const machine = await machines.byId(requireId(id));
  if (!machine || (isPumpDemo(user) && machine.assetCode !== waterPump.assetCode)) {
    throw new ApiError(404, "Machine not found.");
  }
  return machine;
}
```

Replacement:
```ts
import { ApiError, requireId } from "./api";
import { machines } from "./repositories";
import { isPumpDemo, waterPump } from "./demo-machine";
import type { ScopedUser } from "./tenant-scope";

export async function requireMachineAccess(user: ScopedUser, id: string) {
  const machine = await machines.byId(requireId(id));
  if (!machine) throw new ApiError(404, "Machine not found.");
  if (isPumpDemo(user) && machine.assetCode !== waterPump.assetCode) {
    throw new ApiError(404, "Machine not found.");
  }
  if (!isPumpDemo(user) && user.corporationId && machine.corporationId && machine.corporationId.toHexString() !== user.corporationId) {
    throw new ApiError(404, "Machine not found.");
  }
  return machine;
}
```

---

#### Step 1.7 — Update `d:\ThisPC\Documents\ArtureUnity\arture-appsite\src\lib\conversation-types.ts` & `src\lib\conversations.ts`

In `src/lib/conversation-types.ts` (lines 1–16):

Target:
```ts
export type ConversationStatus = "connecting" | "active" | "completed" | "disconnected" | "failed";
export type ConversationSummary = {
  id: string; machineId: string; machineName: string; assetCode: string; model: string;
  status: ConversationStatus; startedAt: string; endedAt: string | null; lastSeenAt: string;
  worker: { id: string; name: string; matchedBy: "phone" } | null;
  endReason: string | null; durationSeconds: number;
  transcriptCount: number; toolCount: number; eventCount: number;
};
```

Replacement:
```ts
export type ConversationStatus = "connecting" | "active" | "completed" | "disconnected" | "failed";
export type ConversationSummary = {
  id: string; machineId: string; machineName: string; assetCode: string; model: string;
  status: ConversationStatus; startedAt: string; endedAt: string | null; lastSeenAt: string;
  worker: { id: string; name: string; matchedBy: "phone" | "config" } | null;
  taskType: string;
  corporationId?: string | null; corporationCode?: string | null;
  factoryId?: string | null; factoryCode?: string | null; factoryName?: string | null;
  source?: "direct" | "relay";
  endReason: string | null; durationSeconds: number;
  transcriptCount: number; toolCount: number; eventCount: number;
};
```

In `src/lib/conversations.ts` (lines 1–52):

Target:
```ts
export function conversationSummary(record: Document, now = new Date()): ConversationSummary {
  const stale = ["connecting", "active"].includes(record.status) && now.getTime() - new Date(record.lastSeenAt).getTime() >= 30000;
  const endedAt = record.endedAt ?? (stale ? record.lastSeenAt : null);
  return {
    id: record.conversationId, machineId: record.machineId.toHexString(), machineName: record.machineName, assetCode: record.assetCode, model: record.model,
    status: stale ? "disconnected" : record.status as ConversationStatus,
    startedAt: record.startedAt.toISOString(), lastSeenAt: record.lastSeenAt.toISOString(), endedAt: endedAt?.toISOString() ?? null,
    worker: record.worker ?? null, endReason: stale ? "heartbeat_lost" : record.endReason ?? null,
    durationSeconds: Math.max(0, Math.floor((new Date(endedAt ?? now).getTime() - record.startedAt.getTime()) / 1000)),
    transcriptCount: record.transcriptCount ?? 0, toolCount: record.toolCount ?? 0, eventCount: record.eventCount ?? 0,
  };
}

const counts = [
  { $lookup: { from: "arture_conversation_events", let: { conversation: "$conversationId" }, pipeline: [
    { $match: { $expr: { $eq: ["$conversationId", "$$conversation"] } } },
    { $group: { _id: null, total: { $sum: 1 }, transcripts: { $sum: { $cond: [{ $and: [{ $eq: ["$kind", "transcript"] }, { $ne: ["$text", ""] }] }, 1, 0] } }, tools: { $sum: { $cond: [{ $eq: ["$kind", "tool"] }, 1, 0] } } } },
  ], as: "eventCounts" } },
  { $set: { eventCount: { $ifNull: [{ $first: "$eventCounts.total" }, 0] }, transcriptCount: { $ifNull: [{ $first: "$eventCounts.transcripts" }, 0] }, toolCount: { $ifNull: [{ $first: "$eventCounts.tools" }, 0] } } },
];

export async function listConversations(db: Db, machineId: string, cursor?: { startedAt: Date; id: string }) {
  const filter = { machineId: new ObjectId(machineId), ...(cursor ? { $or: [{ startedAt: { $lt: cursor.startedAt } }, { startedAt: cursor.startedAt, conversationId: { $lt: cursor.id } }] } : {}) };
  const records = await db.collection("arture_conversations").aggregate([
    { $match: filter }, { $sort: { startedAt: -1, conversationId: -1 } }, { $limit: 51 }, ...counts,
  ]).toArray();
  const page = records.slice(0, 50);
  const last = page.at(-1);
  return { sessions: page.map(record => conversationSummary(record)), nextCursor: records.length > 50 && last ? Buffer.from(JSON.stringify({ startedAt: last.startedAt.toISOString(), id: last.conversationId })).toString("base64url") : null };
}
```

Replacement:
```ts
export function conversationSummary(record: Document, now = new Date()): ConversationSummary {
  // Direct serverless uploads sync periodically (e.g. every 120s), so only relay sessions use the 30s heartbeat stale cutoff.
  const staleWindowMs = record.source === "direct" ? 600_000 : 30_000;
  const stale = ["connecting", "active"].includes(record.status) && now.getTime() - new Date(record.lastSeenAt).getTime() >= staleWindowMs;
  const endedAt = record.endedAt ?? (stale ? record.lastSeenAt : null);
  return {
    id: record.conversationId,
    machineId: record.machineId.toHexString(),
    machineName: record.machineName,
    assetCode: record.assetCode,
    model: record.model,
    status: stale ? "disconnected" : record.status as ConversationStatus,
    startedAt: record.startedAt.toISOString(),
    lastSeenAt: record.lastSeenAt.toISOString(),
    endedAt: endedAt?.toISOString() ?? null,
    worker: record.worker ?? null,
    taskType: typeof record.taskType === "string" && record.taskType ? record.taskType : "Maintenance",
    corporationId: record.corporationId?.toHexString?.() ?? null,
    corporationCode: record.corporationCode ?? null,
    factoryId: record.factoryId?.toHexString?.() ?? null,
    factoryCode: record.factoryCode ?? null,
    factoryName: record.factoryName ?? null,
    source: record.source === "direct" ? "direct" : "relay",
    endReason: stale ? "heartbeat_lost" : record.endReason ?? null,
    durationSeconds: Math.max(0, Math.floor((new Date(endedAt ?? now).getTime() - record.startedAt.getTime()) / 1000)),
    transcriptCount: record.transcriptCount ?? 0,
    toolCount: record.toolCount ?? 0,
    eventCount: record.eventCount ?? 0,
  };
}

const counts = [
  { $lookup: { from: "arture_conversation_events", let: { conversation: "$conversationId" }, pipeline: [
    { $match: { $expr: { $eq: ["$conversationId", "$$conversation"] } } },
    { $group: { _id: null, total: { $sum: 1 }, transcripts: { $sum: { $cond: [{ $and: [{ $eq: ["$kind", "transcript"] }, { $ne: ["$text", ""] }] }, 1, 0] } }, tools: { $sum: { $cond: [{ $eq: ["$kind", "tool"] }, 1, 0] } } } },
  ], as: "eventCounts" } },
  { $set: { eventCount: { $ifNull: [{ $first: "$eventCounts.total" }, 0] }, transcriptCount: { $ifNull: [{ $first: "$eventCounts.transcripts" }, 0] }, toolCount: { $ifNull: [{ $first: "$eventCounts.tools" }, 0] } } },
];

export type ConversationListQuery = {
  machineId?: string;
  machineIds?: ObjectId[];
  workerId?: string;
  factoryId?: string;
  corporationId?: string;
  taskType?: string;
  sort?: "newest" | "oldest" | "worker" | "taskType";
  cursor?: { startedAt: Date; id: string };
};

export async function listConversations(db: Db, queryOrMachineId: string | ConversationListQuery, legacyCursor?: { startedAt: Date; id: string }) {
  const opts: ConversationListQuery = typeof queryOrMachineId === "string"
    ? { machineId: queryOrMachineId, cursor: legacyCursor }
    : queryOrMachineId;

  const filter: Record<string, unknown> = {};
  if (opts.machineId) filter.machineId = new ObjectId(opts.machineId);
  else if (opts.machineIds) filter.machineId = { $in: opts.machineIds };
  if (opts.workerId) filter["worker.id"] = opts.workerId;
  if (opts.factoryId && ObjectId.isValid(opts.factoryId)) filter.factoryId = new ObjectId(opts.factoryId);
  if (opts.corporationId && ObjectId.isValid(opts.corporationId)) filter.corporationId = new ObjectId(opts.corporationId);
  if (opts.taskType && opts.taskType !== "all") filter.taskType = opts.taskType;

  const sortMode = opts.sort ?? "newest";
  const sortStage: Record<string, 1 | -1> = sortMode === "oldest"
    ? { startedAt: 1, conversationId: 1 }
    : sortMode === "worker"
      ? { "worker.name": 1, startedAt: -1, conversationId: -1 }
      : sortMode === "taskType"
        ? { taskType: 1, startedAt: -1, conversationId: -1 }
        : { startedAt: -1, conversationId: -1 };

  if (opts.cursor && (sortMode === "newest" || sortMode === "oldest")) {
    const op = sortMode === "oldest" ? "$gt" : "$lt";
    filter.$or = [
      { startedAt: { [op]: opts.cursor.startedAt } },
      { startedAt: opts.cursor.startedAt, conversationId: { [op]: opts.cursor.id } },
    ];
  }

  const records = await db.collection("arture_conversations").aggregate([
    { $match: filter },
    { $sort: sortStage },
    { $limit: 51 },
    ...counts,
  ]).toArray();
  const page = records.slice(0, 50);
  const last = page.at(-1);
  const canPage = sortMode === "newest" || sortMode === "oldest";
  return {
    sessions: page.map(record => conversationSummary(record)),
    nextCursor: canPage && records.length > 50 && last ? Buffer.from(JSON.stringify({ startedAt: last.startedAt.toISOString(), id: last.conversationId })).toString("base64url") : null,
  };
}
```

---

#### Step 1.8 — Update `d:\ThisPC\Documents\ArtureUnity\arture-appsite\src\lib\workspace-dashboard.ts`
Support optional `{ factoryId, workerId }` filtering while keeping `getWorkspaceDashboard(db, { email: "admin@arture.demo" })` 100% compatible with `tests/water-pump.test.ts`:

Target (entire file `src/lib/workspace-dashboard.ts`, lines 1–42):
```ts
import type { Db } from "mongodb";
import { visibleMachineFilter, waterPump } from "./demo-machine";
import { conversationSummary } from "./conversations";
import { getAppConnections } from "./app-connections";

export async function getWorkspaceDashboard(db: Db, user: { email?: string }) {
  const col = db.collection("arture_machines");
  const existing = await col.findOne({ assetCode: waterPump.assetCode, archivedAt: null });
  if (!existing) {
    const now = new Date();
    await col.updateOne(
      { assetCode: waterPump.assetCode },
      { $setOnInsert: { ...waterPump, seedKey: "arture-demo-water-pump-v1", archivedAt: null, createdAt: now, updatedAt: now } },
      { upsert: true }
    );
  }
  const machines = await col.find({ ...visibleMachineFilter(user), archivedAt: null }).toArray();
  const ids = machines.map(machine => machine._id);
  const machineNames = new Map(machines.map(machine => [machine._id.toHexString(), machine.name as string]));
  const logFilter = { machineId: { $in: ids }, archivedAt: null };
  const documentFilter = { machineId: { $in: ids } };
  const [logs, documents, changes, documentCount, workEventCount, conversations, conversationCount] = await Promise.all([
    db.collection("arture_maintenance_logs").find(logFilter).sort({ createdAt: -1 }).limit(30).toArray(),
    db.collection("arture_document_records").find(documentFilter).sort({ createdAt: -1 }).limit(30).toArray(),
    db.collection("arture_activity_events").find({ entityType: "machine", entityId: { $in: ids }, action: { $in: ["created", "updated", "deleted document"] } }).sort({ createdAt: -1 }).limit(30).toArray(),
    db.collection("arture_document_records").countDocuments(documentFilter),
    db.collection("arture_maintenance_logs").countDocuments(logFilter),
    db.collection("arture_conversations").find({ machineId: { $in: ids } }).sort({ startedAt: -1 }).limit(30).toArray(),
    db.collection("arture_conversations").countDocuments({ machineId: { $in: ids } }),
  ]);
  const recentActivity = [
    ...conversations.map(session => ({ id: `session-${session.conversationId}`, machineId: session.machineId.toHexString(), machineName: session.machineName, kind: "conversation", summary: `Voice session · ${session.worker?.name ?? "Unassigned"} · ${conversationSummary(session).status}`, occurredAt: session.startedAt })),
    ...logs.map(log => ({ id: `work-${log._id}`, machineId: log.machineId.toHexString(), machineName: machineNames.get(log.machineId.toHexString()), kind: "work", summary: `${log.technicianName}: ${log.notes}`, occurredAt: log.createdAt ?? log.serviceDate })),
    ...documents.map(document => ({ id: `document-${document._id}`, machineId: document.machineId.toHexString(), machineName: machineNames.get(document.machineId.toHexString()), kind: "document", summary: `Uploaded ${document.originalName}`, occurredAt: document.createdAt })),
    ...changes.map(change => ({ id: `activity-${change._id}`, machineId: change.entityId.toHexString(), machineName: machineNames.get(change.entityId.toHexString()), kind: "machine", summary: change.action === "deleted document" ? "Removed a document" : `Machine record ${change.action}`, occurredAt: change.createdAt })),
  ].sort((a, b) => new Date(b.occurredAt).getTime() - new Date(a.occurredAt).getTime()).slice(0, 30);
  return {
    metrics: { registered: machines.length, operational: machines.filter(machine => machine.status === "operational").length, attention: machines.filter(machine => machine.status !== "operational").length, documents: documentCount, workEvents: workEventCount, conversations: conversationCount },
    connections: await getAppConnections(db, machines.map(machine => machine.assetCode)),
    recentActivity,
  };
}
```

Replacement:
```ts
import { ObjectId, type Db } from "mongodb";
import { isPumpDemo, waterPump } from "./demo-machine";
import { conversationSummary } from "./conversations";
import { getAppConnections } from "./app-connections";
import { machineScopeForUser, type ScopedUser } from "./tenant-scope";

export async function getWorkspaceDashboard(db: Db, user: ScopedUser, filters?: { factoryId?: string; workerId?: string }) {
  const col = db.collection("arture_machines");
  const existing = await col.findOne({ assetCode: waterPump.assetCode, archivedAt: null });
  if (!existing && (!user.corporationId || isPumpDemo(user))) {
    const now = new Date();
    await col.updateOne(
      { assetCode: waterPump.assetCode },
      { $setOnInsert: { ...waterPump, seedKey: "arture-demo-water-pump-v1", archivedAt: null, createdAt: now, updatedAt: now } },
      { upsert: true }
    );
  }
  const machineFilter = machineScopeForUser(user, filters?.factoryId);
  const machines = await col.find({ ...machineFilter, archivedAt: null }).toArray();
  const ids = machines.map(machine => machine._id);
  const machineNames = new Map(machines.map(machine => [machine._id.toHexString(), machine.name as string]));
  const workerObjectId = filters?.workerId && ObjectId.isValid(filters.workerId) ? new ObjectId(filters.workerId) : undefined;
  const logFilter: Record<string, unknown> = { machineId: { $in: ids }, archivedAt: null, ...(workerObjectId ? { technicianId: workerObjectId } : {}) };
  const documentFilter = { machineId: { $in: ids } };
  const convFilter: Record<string, unknown> = { machineId: { $in: ids }, ...(filters?.workerId ? { "worker.id": filters.workerId } : {}) };
  const [logs, documents, changes, documentCount, workEventCount, conversations, conversationCount] = await Promise.all([
    db.collection("arture_maintenance_logs").find(logFilter).sort({ createdAt: -1 }).limit(30).toArray(),
    db.collection("arture_document_records").find(documentFilter).sort({ createdAt: -1 }).limit(30).toArray(),
    db.collection("arture_activity_events").find({ entityType: "machine", entityId: { $in: ids }, action: { $in: ["created", "updated", "deleted document"] } }).sort({ createdAt: -1 }).limit(30).toArray(),
    db.collection("arture_document_records").countDocuments(documentFilter),
    db.collection("arture_maintenance_logs").countDocuments(logFilter),
    db.collection("arture_conversations").find(convFilter).sort({ startedAt: -1 }).limit(30).toArray(),
    db.collection("arture_conversations").countDocuments(convFilter),
  ]);
  const recentActivity = [
    ...conversations.map(session => {
      const taskType = typeof session.taskType === "string" && session.taskType ? session.taskType : "Maintenance";
      return {
        id: `session-${session.conversationId}`,
        machineId: session.machineId.toHexString(),
        machineName: session.machineName,
        kind: "conversation",
        summary: `Voice session · ${session.worker?.name ?? "Unassigned"} (${taskType}) · ${conversationSummary(session).status}`,
        occurredAt: session.startedAt,
      };
    }),
    ...logs.map(log => ({ id: `work-${log._id}`, machineId: log.machineId.toHexString(), machineName: machineNames.get(log.machineId.toHexString()), kind: "work", summary: `${log.technicianName} (${log.taskType ?? "Maintenance"}): ${log.notes}`, occurredAt: log.createdAt ?? log.serviceDate })),
    ...documents.map(document => ({ id: `document-${document._id}`, machineId: document.machineId.toHexString(), machineName: machineNames.get(document.machineId.toHexString()), kind: "document", summary: `Uploaded ${document.originalName}`, occurredAt: document.createdAt })),
    ...changes.map(change => ({ id: `activity-${change._id}`, machineId: change.entityId.toHexString(), machineName: machineNames.get(change.entityId.toHexString()), kind: "machine", summary: change.action === "deleted document" ? "Removed a document" : `Machine record ${change.action}`, occurredAt: change.createdAt })),
  ].sort((a, b) => new Date(b.occurredAt).getTime() - new Date(a.occurredAt).getTime()).slice(0, 30);
  return {
    metrics: { registered: machines.length, operational: machines.filter(machine => machine.status === "operational").length, attention: machines.filter(machine => machine.status !== "operational").length, documents: documentCount, workEvents: workEventCount, conversations: conversationCount },
    connections: await getAppConnections(db, machines.map(machine => machine.assetCode)),
    recentActivity,
  };
}
```

---

#### Step 1.9 — Update `scripts/db-indexes.ts` & `scripts/db-seed.ts`

In `d:\ThisPC\Documents\ArtureUnity\arture-appsite\scripts\db-indexes.ts` (lines 11–28):

Target:
```ts
  await Promise.all([
    db.collection("arture_app_connections").createIndex({ connectionId: 1 }, { unique: true, sparse: true }),
    db.collection("arture_app_connections").createIndex({ assetCode: 1, lastSeenAt: -1 }),
    db.collection(artureCollectionNames.users).createIndex({ email: 1 }, { unique: true }),
    db.collection(artureCollectionNames.sessions).createIndex({ tokenHash: 1 }, { unique: true }),
    db.collection(artureCollectionNames.sessions).createIndex({ expiresAt: 1 }, { expireAfterSeconds: 0 }),
    db.collection(artureCollectionNames.machines).createIndex({ assetCode: 1 }, { unique: true }),
    db.collection(artureCollectionNames.machines).createIndex({ seedKey: 1 }, { unique: true, sparse: true }),
    db.collection(artureCollectionNames.machines).createIndex({ status: 1, archivedAt: 1 }),
    db.collection(artureCollectionNames.technicians).createIndex({ active: 1, name: 1 }),
    db.collection(artureCollectionNames.technicians).createIndex({ seedKey: 1 }, { unique: true, sparse: true }),
    db.collection(artureCollectionNames.logs).createIndex({ machineId: 1, serviceDate: -1 }),
    db.collection(artureCollectionNames.logs).createIndex({ seedKey: 1 }, { unique: true, sparse: true }),
    db.collection(artureCollectionNames.documents).createIndex({ machineId: 1, createdAt: -1 }),
    db.collection(artureCollectionNames.activity).createIndex({ createdAt: -1 }),
  ]);
```

Replacement:
```ts
  await Promise.all([
    db.collection("arture_app_connections").createIndex({ connectionId: 1 }, { unique: true, sparse: true }),
    db.collection("arture_app_connections").createIndex({ assetCode: 1, lastSeenAt: -1 }),
    db.collection(artureCollectionNames.corporations).createIndex({ code: 1 }, { unique: true }),
    db.collection(artureCollectionNames.factories).createIndex({ corporationId: 1, code: 1 }, { unique: true }),
    db.collection(artureCollectionNames.users).createIndex({ email: 1 }, { unique: true }),
    db.collection(artureCollectionNames.sessions).createIndex({ tokenHash: 1 }, { unique: true }),
    db.collection(artureCollectionNames.sessions).createIndex({ expiresAt: 1 }, { expireAfterSeconds: 0 }),
    db.collection(artureCollectionNames.machines).createIndex({ assetCode: 1 }, { unique: true }),
    db.collection(artureCollectionNames.machines).createIndex({ corporationId: 1, factoryId: 1, archivedAt: 1 }),
    db.collection(artureCollectionNames.machines).createIndex({ seedKey: 1 }, { unique: true, sparse: true }),
    db.collection(artureCollectionNames.machines).createIndex({ status: 1, archivedAt: 1 }),
    db.collection(artureCollectionNames.technicians).createIndex({ corporationId: 1, factoryId: 1, active: 1, name: 1 }),
    db.collection(artureCollectionNames.technicians).createIndex({ seedKey: 1 }, { unique: true, sparse: true }),
    db.collection(artureCollectionNames.logs).createIndex({ machineId: 1, serviceDate: -1 }),
    db.collection(artureCollectionNames.logs).createIndex({ technicianId: 1, serviceDate: -1 }),
    db.collection(artureCollectionNames.logs).createIndex({ seedKey: 1 }, { unique: true, sparse: true }),
    db.collection(artureCollectionNames.documents).createIndex({ machineId: 1, createdAt: -1 }),
    db.collection(artureCollectionNames.activity).createIndex({ createdAt: -1 }),
    db.collection("arture_conversations").createIndex({ "worker.id": 1, startedAt: -1 }),
    db.collection("arture_conversations").createIndex({ corporationId: 1, factoryId: 1, startedAt: -1 }),
  ]);
```

In `d:\ThisPC\Documents\ArtureUnity\arture-appsite\scripts\db-seed.ts` (lines 1–17):

Target:
```ts
import { hashPassword } from "../src/lib/password";
import { users } from "../src/lib/repositories";
import { validateArtureEnvironment } from "../src/lib/env";
import { closeArtureDb } from "../src/lib/db";

async function main() {
  const environment = validateArtureEnvironment();
  const email = process.env.ARTURE_SEED_ADMIN_EMAIL?.trim().toLowerCase();
  const password = process.env.ARTURE_SEED_ADMIN_PASSWORD;
  if (!email || !password || password.length < 12) {
    throw new Error("Set ARTURE_SEED_ADMIN_EMAIL and ARTURE_SEED_ADMIN_PASSWORD (12+ characters) before seeding.");
  }
  if (await users.byEmail(email)) { console.log(`Admin already exists in ${environment.mongodbDatabase}; no changes made.`); return; }
  await users.create({ email, name: process.env.ARTURE_SEED_ADMIN_NAME?.trim() || "Arture Admin", passwordHash: await hashPassword(password), role: "admin" });
  console.log(`Admin created in ${environment.mongodbDatabase}.`);
}
main().catch((error: unknown) => { console.error(error); process.exitCode = 1; }).finally(closeArtureDb);
```

Replacement:
```ts
import { hashPassword } from "../src/lib/password";
import { users } from "../src/lib/repositories";
import { validateArtureEnvironment } from "../src/lib/env";
import { closeArtureDb, getArtureDb } from "../src/lib/db";
import { ensureDefaultCorpAndFactory } from "../src/lib/tenant-scope";

async function main() {
  const environment = validateArtureEnvironment();
  const db = await getArtureDb();
  const { corp } = await ensureDefaultCorpAndFactory(db);

  const email = process.env.ARTURE_SEED_ADMIN_EMAIL?.trim().toLowerCase();
  const password = process.env.ARTURE_SEED_ADMIN_PASSWORD;
  if (!email || !password || password.length < 12) {
    throw new Error("Set ARTURE_SEED_ADMIN_EMAIL and ARTURE_SEED_ADMIN_PASSWORD (12+ characters) before seeding.");
  }
  if (await users.byEmail(email)) { console.log(`Admin already exists in ${environment.mongodbDatabase}; no changes made.`); return; }
  const role = process.env.ARTURE_SEED_ROLE === "corporate_owner" ? "corporate_owner" : "admin";
  await users.create({
    email,
    name: process.env.ARTURE_SEED_ADMIN_NAME?.trim() || "Arture Corporate Owner",
    passwordHash: await hashPassword(password),
    role,
    corporationId: corp._id,
    corporationCode: corp.code,
    corporationName: corp.name,
  });
  console.log(`${role} user created in ${environment.mongodbDatabase} for corporation ${corp.code}.`);
}
main().catch((error: unknown) => { console.error(error); process.exitCode = 1; }).finally(closeArtureDb);
```

---

#### Step 1.10 — Create Serverless Conversation Ingestion & Factory Routes

1. Create `d:\ThisPC\Documents\ArtureUnity\arture-appsite\src\app\api\conversations\ingest\route.ts`:
```ts
import { ObjectId } from "mongodb";
import { NextResponse } from "next/server";
import { apiError } from "@/lib/api";
import { getArtureDb } from "@/lib/db";
import { requireIngestKey } from "@/lib/ingest";
import { phoneIdentity } from "@/lib/phone";
import { corporations, factories, machines, technicians } from "@/lib/repositories";
import { conversationIngestSchema } from "@/lib/schemas";
import { ensureDefaultCorpAndFactory } from "@/lib/tenant-scope";

export const runtime = "nodejs";

const maxText = 24_000;
function trimText(value: unknown) {
  return typeof value === "string" ? value.slice(0, maxText) : "";
}
function redactSecrets(value: unknown, depth = 0): unknown {
  if (depth > 6) return "[truncated]";
  if (typeof value === "string") {
    try {
      return redactSecrets(JSON.parse(value), depth + 1);
    } catch {
      return trimText(value);
    }
  }
  if (Array.isArray(value)) return value.slice(0, 100).map((item) => redactSecrets(item, depth + 1));
  if (value && typeof value === "object") {
    return Object.fromEntries(
      Object.entries(value)
        .slice(0, 100)
        .filter(([key]) => !/authorization|password|secret|api.?key|access.?token|ingest.?key/i.test(key))
        .map(([key, item]) => [key, typeof item === "string" ? trimText(item) : item && typeof item === "object" ? redactSecrets(item, depth + 1) : item])
    );
  }
  return value ?? null;
}

export async function POST(request: Request) {
  try {
    requireIngestKey(request);
    const input = conversationIngestSchema.parse(await request.json());
    const db = await getArtureDb();
    const { corp: fallbackCorp, factory: fallbackFactory } = await ensureDefaultCorpAndFactory(db);

    const corp = input.corporationCode
      ? await corporations.upsertByCode(input.corporationCode, input.corporationCode)
      : fallbackCorp;

    let factory = input.factoryCode
      ? await factories.byCode(input.factoryCode, corp._id)
      : fallbackFactory;
    if (!factory && input.factoryCode) {
      const createdFactory = await db.collection("arture_factories").insertOne({
        corporationId: corp._id,
        corporationCode: corp.code,
        corporationName: corp.name,
        code: input.factoryCode,
        name: input.factoryCode,
        location: "Configured Plant",
        createdAt: new Date(),
        updatedAt: new Date(),
      });
      factory = await db.collection("arture_factories").findOne({ _id: createdFactory.insertedId });
    }

    let machine = await machines.byAssetCode(input.assetCode);
    if (!machine) {
      const created = await db.collection("arture_machines").insertOne({
        assetCode: input.assetCode.toUpperCase(),
        name: input.assetCode.toUpperCase(),
        model: input.model,
        location: factory?.location ?? "Plant Floor",
        status: "operational",
        corporationId: corp._id,
        corporationCode: corp.code,
        factoryId: factory?._id,
        factoryCode: factory?.code,
        factoryName: factory?.name,
        archivedAt: null,
        createdAt: new Date(),
        updatedAt: new Date(),
      });
      machine = await db.collection("arture_machines").findOne({ _id: created.insertedId });
    }

    const corpId = (machine?.corporationId as ObjectId | undefined) ?? corp._id;
    const factoryId = (machine?.factoryId as ObjectId | undefined) ?? factory?._id;
    const factoryCode = (machine?.factoryCode as string | undefined) ?? factory?.code;
    const factoryName = (machine?.factoryName as string | undefined) ?? factory?.name;

    let matchedWorker: { id: string; name: string; matchedBy: "phone" | "config" } | null = null;
    if (input.workerPhone && input.workerPhone.replace(/\D/g, "").length >= 7) {
      const phoneMatches = await technicians.matchesByPhone(input.workerPhone);
      if (phoneMatches.length === 1 && phoneMatches[0]._id) {
        matchedWorker = { id: phoneMatches[0]._id.toHexString(), name: phoneMatches[0].name, matchedBy: "phone" };
      } else if (phoneMatches.length === 0 && input.workerName) {
        const cleanPhone = input.workerPhone.trim();
        const inserted = await db.collection("arture_technicians").insertOne({
          name: input.workerName.trim(),
          specialty: "Field Operations",
          phone: cleanPhone,
          active: true,
          corporationId: corpId,
          corporationCode: corp.code,
          factoryId,
          factoryCode,
          factoryName,
          createdAt: new Date(),
          updatedAt: new Date(),
        });
        matchedWorker = { id: inserted.insertedId.toHexString(), name: input.workerName.trim(), matchedBy: "config" };
      }
    } else if (input.workerName) {
      const allTechs = await technicians.list({ corporationId: corpId });
      const exact = allTechs.find((t) => t.name.toLowerCase() === input.workerName!.trim().toLowerCase() && (!factoryId || !t.factoryId || t.factoryId.equals(factoryId)));
      if (exact?._id) {
        matchedWorker = { id: exact._id.toHexString(), name: exact.name, matchedBy: "config" };
      }
    }

    const lastSeen = input.lastSeenAt ?? input.endedAt ?? new Date();
    await db.collection("arture_conversations").updateOne(
      { conversationId: input.conversationId },
      {
        $setOnInsert: {
          conversationId: input.conversationId,
          connectionId: input.conversationId,
          machineId: machine!._id,
          machineName: machine!.name,
          assetCode: machine!.assetCode,
          startedAt: input.startedAt,
        },
        $set: {
          model: input.model,
          status: input.status,
          lastSeenAt: lastSeen,
          endedAt: input.endedAt ?? null,
          endReason: input.endReason ?? null,
          taskType: input.taskType,
          source: "direct",
          corporationId: corpId,
          corporationCode: corp.code,
          factoryId: factoryId ?? null,
          factoryCode: factoryCode ?? null,
          factoryName: factoryName ?? null,
          ...(matchedWorker ? { worker: matchedWorker } : {}),
        },
      },
      { upsert: true }
    );

    if (input.events.length > 0) {
      const now = new Date();
      await db.collection("arture_conversation_events").bulkWrite(
        input.events.map((evt) => ({
          updateOne: {
            filter: { conversationId: input.conversationId, eventKey: evt.eventKey },
            update: {
              $set: {
                conversationId: input.conversationId,
                eventKey: evt.eventKey,
                sequence: evt.sequence,
                kind: evt.kind,
                occurredAt: evt.occurredAt,
                updatedAt: evt.updatedAt ?? now,
                status: evt.status,
                ...(evt.role ? { role: evt.role } : {}),
                ...(evt.text !== undefined ? { text: trimText(evt.text) } : {}),
                ...(evt.name ? { name: evt.name } : {}),
                ...(evt.callId ? { callId: evt.callId } : {}),
                ...(evt.arguments !== undefined ? { arguments: redactSecrets(evt.arguments) } : {}),
                ...(evt.result !== undefined ? { result: redactSecrets(evt.result) } : {}),
                ...(evt.responseId ? { responseId: evt.responseId } : {}),
                ...(evt.component ? { component: evt.component } : {}),
                ...(evt.code ? { code: evt.code } : {}),
                ...(evt.query ? { query: trimText(evt.query) } : {}),
                ...(evt.mode ? { mode: evt.mode } : {}),
                ...(evt.backend ? { backend: evt.backend } : {}),
                ...(evt.durationMs !== undefined ? { durationMs: evt.durationMs } : {}),
                ...(evt.sources ? { sources: redactSecrets(evt.sources) } : {}),
              },
            },
            upsert: true,
          },
        })),
        { ordered: false }
      );
    }

    return NextResponse.json({
      ok: true,
      conversationId: input.conversationId,
      acceptedEvents: input.events.length,
      worker: matchedWorker,
      corporationCode: corp.code,
      factoryCode: factoryCode ?? null,
      matchedPhoneDigits: input.workerPhone ? phoneIdentity(input.workerPhone).slice(-4) : null,
    });
  } catch (error) {
    return apiError(error);
  }
}
```

2. Create `d:\ThisPC\Documents\ArtureUnity\arture-appsite\src\app\api\factories\route.ts`:
```ts
import { ObjectId } from "mongodb";
import { NextResponse } from "next/server";
import { apiError, jsonId, requireUser } from "@/lib/api";
import { getArtureDb } from "@/lib/db";
import { corporations, factories } from "@/lib/repositories";
import { ensureDefaultCorpAndFactory, isPrivilegedManager } from "@/lib/tenant-scope";

export const runtime = "nodejs";
export const dynamic = "force-dynamic";

export async function GET() {
  try {
    const user = await requireUser();
    const db = await getArtureDb();
    await ensureDefaultCorpAndFactory(db);
    const filter = user.corporationId && ObjectId.isValid(user.corporationId)
      ? { corporationId: new ObjectId(user.corporationId) }
      : {};
    const list = await factories.list(filter);
    return NextResponse.json({ factories: list.map(jsonId) }, { headers: { "Cache-Control": "no-store" } });
  } catch (error) {
    return apiError(error);
  }
}

export async function POST(request: Request) {
  try {
    const user = await requireUser();
    if (!isPrivilegedManager(user.role)) {
      return NextResponse.json({ error: "Corporate owner or admin access required." }, { status: 403 });
    }
    const body = await request.json();
    const db = await getArtureDb();
    const { corp: defaultCorp } = await ensureDefaultCorpAndFactory(db);
    const corp = user.corporationId && ObjectId.isValid(user.corporationId)
      ? (await corporations.byId(new ObjectId(user.corporationId))) ?? defaultCorp
      : body.corporationCode
        ? await corporations.upsertByCode(String(body.corporationCode), String(body.corporationCode))
        : defaultCorp;
    const result = await factories.create(body, corp);
    const created = await factories.byId(result.insertedId.toHexString());
    return NextResponse.json({ factory: jsonId(created!) }, { status: 201 });
  } catch (error) {
    return apiError(error);
  }
}
```

---

#### Step 1.11 — Update Existing Auth & Resource API Routes in `arture-appsite`

1. `src/app/api/auth/login/route.ts` (line 16):
Target:
```ts
    const response = NextResponse.json({ user: { id: user._id!.toHexString(), email: user.email, name: user.name, role: user.role } });
```
Replacement:
```ts
    const response = NextResponse.json({
      user: {
        id: user._id!.toHexString(),
        email: user.email,
        name: user.name,
        role: user.role,
        demoAccount: user.demoAccount === true,
        corporationId: user.corporationId?.toHexString(),
        corporationCode: user.corporationCode,
        corporationName: user.corporationName,
      },
    });
```

2. `src/app/api/auth/signup/route.ts` (lines 1–28):
Target:
```ts
import { NextResponse } from "next/server";
import { signupSchema } from "@/lib/schemas";
import { users } from "@/lib/repositories";
import { hashPassword } from "@/lib/password";
import { createSession, setSessionCookie } from "@/lib/session";

export const runtime = "nodejs";

export async function POST(request: Request) {
  try {
    const input = signupSchema.parse(await request.json());
    if (await users.byEmail(input.email)) return NextResponse.json({ error: "An account already exists for this email." }, { status: 409 });
    const created = await users.create({
      email: input.email,
      name: input.name,
      passwordHash: await hashPassword(input.password),
      role: "technician",
      demoAccount: process.env.ARTURE_DEMO_MODE === "true",
    });
    const user = { id: created.insertedId.toHexString(), email: input.email, name: input.name, role: "technician" as const, demoAccount: process.env.ARTURE_DEMO_MODE === "true" };
    const response = NextResponse.json({ user }, { status: 201 });
    setSessionCookie(response, await createSession(created.insertedId));
    return response;
  } catch (error) {
    if (typeof error === "object" && error && "code" in error && error.code === 11000) return NextResponse.json({ error: "An account already exists for this email." }, { status: 409 });
    return NextResponse.json({ error: "Use a name, valid email, and a password of at least 12 characters." }, { status: 400 });
  }
}
```
Replacement:
```ts
import { NextResponse } from "next/server";
import { signupSchema } from "@/lib/schemas";
import { corporations, users } from "@/lib/repositories";
import { hashPassword } from "@/lib/password";
import { createSession, setSessionCookie } from "@/lib/session";
import { getArtureDb } from "@/lib/db";
import { ensureDefaultCorpAndFactory } from "@/lib/tenant-scope";

export const runtime = "nodejs";

export async function POST(request: Request) {
  try {
    const input = signupSchema.parse(await request.json());
    if (await users.byEmail(input.email)) return NextResponse.json({ error: "An account already exists for this email." }, { status: 409 });

    let corpData: { corporationId?: import("mongodb").ObjectId; corporationCode?: string; corporationName?: string } = {};
    if (input.role === "corporate_owner" || input.corporationCode) {
      const db = await getArtureDb();
      const { corp: defaultCorp } = await ensureDefaultCorpAndFactory(db);
      const corp = input.corporationCode
        ? await corporations.upsertByCode(input.corporationCode, input.corporationName ?? input.corporationCode)
        : defaultCorp;
      corpData = {
        corporationId: corp._id,
        corporationCode: corp.code,
        corporationName: corp.name,
      };
    }

    const demoFlag = process.env.ARTURE_DEMO_MODE === "true" && input.role !== "corporate_owner";
    const created = await users.create({
      email: input.email,
      name: input.name,
      passwordHash: await hashPassword(input.password),
      role: input.role,
      ...corpData,
      demoAccount: demoFlag,
    });
    const user = {
      id: created.insertedId.toHexString(),
      email: input.email,
      name: input.name,
      role: input.role,
      demoAccount: demoFlag,
      corporationId: corpData.corporationId?.toHexString(),
      corporationCode: corpData.corporationCode,
      corporationName: corpData.corporationName,
    };
    const response = NextResponse.json({ user }, { status: 201 });
    setSessionCookie(response, await createSession(created.insertedId));
    return response;
  } catch (error) {
    if (typeof error === "object" && error && "code" in error && error.code === 11000) return NextResponse.json({ error: "An account already exists for this email." }, { status: 409 });
    return NextResponse.json({ error: "Use a name, valid email, and a password of at least 12 characters." }, { status: 400 });
  }
}
```

3. `src/app/api/machines/route.ts` (lines 1–7):
Target:
```ts
import { isPumpDemo, visibleMachineFilter } from "@/lib/demo-machine";
import { NextResponse } from "next/server";
import { activity, machines } from "@/lib/repositories";
import { apiError, jsonId, requireUser } from "@/lib/api";
export const runtime = "nodejs";
export async function GET() { try { const user = await requireUser(); return NextResponse.json({ machines: (await machines.list(visibleMachineFilter(user))).map(jsonId) }); } catch (e) { return apiError(e); } }
export async function POST(request: Request) { try { const user = await requireUser(); if (user.role !== "admin") return NextResponse.json({ error: "Admin access required." }, { status: 403 }); if (isPumpDemo(user)) return NextResponse.json({ error: "The demo workspace is dedicated to the water pump." }, { status: 409 }); const result = await machines.create(await request.json()); await activity.record({ actorId: new (await import("mongodb")).ObjectId(user.id), action: "created", entityType: "machine", entityId: result.insertedId }); return NextResponse.json({ machine: jsonId((await machines.byId(result.insertedId.toHexString()))!) }, { status: 201 }); } catch (e) { return apiError(e); } }
```
Replacement:
```ts
import { isPumpDemo } from "@/lib/demo-machine";
import { NextResponse } from "next/server";
import { ObjectId } from "mongodb";
import { activity, factories, machines } from "@/lib/repositories";
import { apiError, jsonId, requireUser } from "@/lib/api";
import { getArtureDb } from "@/lib/db";
import { ensureDefaultCorpAndFactory, isPrivilegedManager, machineScopeForUser } from "@/lib/tenant-scope";

export const runtime = "nodejs";

export async function GET(request: Request) {
  try {
    const user = await requireUser();
    const factoryId = new URL(request.url).searchParams.get("factoryId") ?? undefined;
    const db = await getArtureDb();
    await ensureDefaultCorpAndFactory(db);
    return NextResponse.json({ machines: (await machines.list(machineScopeForUser(user, factoryId))).map(jsonId) });
  } catch (e) {
    return apiError(e);
  }
}

export async function POST(request: Request) {
  try {
    const user = await requireUser();
    if (!isPrivilegedManager(user.role)) return NextResponse.json({ error: "Corporate owner or admin access required." }, { status: 403 });
    if (isPumpDemo(user)) return NextResponse.json({ error: "The demo workspace is dedicated to the water pump." }, { status: 409 });
    const body = await request.json();
    const db = await getArtureDb();
    const { corp: defaultCorp, factory: defaultFactory } = await ensureDefaultCorpAndFactory(db);
    const factory = typeof body?.factoryId === "string" && ObjectId.isValid(body.factoryId)
      ? await factories.byId(body.factoryId)
      : defaultFactory;
    const tenant = {
      corporationId: user.corporationId ? new ObjectId(user.corporationId) : (factory?.corporationId ?? defaultCorp._id!),
      corporationCode: user.corporationCode ?? factory?.corporationCode ?? defaultCorp.code,
      factoryId: factory?._id,
      factoryCode: factory?.code,
      factoryName: factory?.name,
    };
    const result = await machines.create(body, tenant);
    await activity.record({ actorId: new ObjectId(user.id), action: "created", entityType: "machine", entityId: result.insertedId });
    return NextResponse.json({ machine: jsonId((await machines.byId(result.insertedId.toHexString()))!) }, { status: 201 });
  } catch (e) {
    return apiError(e);
  }
}
```

4. `src/app/api/machines/[id]/route.ts` (lines 9–10, update `role` check from `user.role !== "admin"` to `!isPrivilegedManager(user.role)`):
Target:
```ts
import { requireMachineAccess } from "@/lib/machine-access";
import { isPumpDemo, waterPump } from "@/lib/demo-machine";
import { NextResponse } from "next/server";
import { machines } from "@/lib/repositories";
import { apiError, jsonId, requireId, requireUser } from "@/lib/api";
export const runtime = "nodejs";
type Ctx = { params: Promise<{ id: string }> };
export async function GET(_: Request, { params }: Ctx) { try { const user = await requireUser(); const machine = await requireMachineAccess(user, (await params).id); if (!machine) return NextResponse.json({ error: "Machine not found." }, { status: 404 }); return NextResponse.json({ machine: jsonId(machine) }); } catch (e) { return apiError(e); } }
export async function PATCH(request: Request, { params }: Ctx) { try { const user = await requireUser(); if (user.role !== "admin") return NextResponse.json({ error: "Admin access required." }, { status: 403 }); const id = requireId((await params).id); await requireMachineAccess(user, id); const input = await request.json(); if (isPumpDemo(user) && (input.assetCode !== waterPump.assetCode || input.name !== waterPump.name || input.model !== waterPump.model)) return NextResponse.json({ error: "The demo pump identity is fixed." }, { status: 409 }); const machine = await machines.update(id, input); if (!machine) return NextResponse.json({ error: "Machine not found." }, { status: 404 }); return NextResponse.json({ machine: jsonId(machine) }); } catch (e) { return apiError(e); } }
export async function DELETE(_: Request, { params }: Ctx) { try { const user = await requireUser(); if (user.role !== "admin") return NextResponse.json({ error: "Admin access required." }, { status: 403 }); const id = requireId((await params).id); await requireMachineAccess(user, id); if (isPumpDemo(user)) return NextResponse.json({ error: "The demo pump cannot be archived." }, { status: 409 }); const result = await machines.archive(id); return new NextResponse(null, { status: result.matchedCount ? 204 : 404 }); } catch (e) { return apiError(e); } }
```
Replacement:
```ts
import { requireMachineAccess } from "@/lib/machine-access";
import { isPumpDemo, waterPump } from "@/lib/demo-machine";
import { isPrivilegedManager } from "@/lib/tenant-scope";
import { NextResponse } from "next/server";
import { machines } from "@/lib/repositories";
import { apiError, jsonId, requireId, requireUser } from "@/lib/api";
export const runtime = "nodejs";
type Ctx = { params: Promise<{ id: string }> };
export async function GET(_: Request, { params }: Ctx) { try { const user = await requireUser(); const machine = await requireMachineAccess(user, (await params).id); if (!machine) return NextResponse.json({ error: "Machine not found." }, { status: 404 }); return NextResponse.json({ machine: jsonId(machine) }); } catch (e) { return apiError(e); } }
export async function PATCH(request: Request, { params }: Ctx) { try { const user = await requireUser(); if (!isPrivilegedManager(user.role)) return NextResponse.json({ error: "Corporate owner or admin access required." }, { status: 403 }); const id = requireId((await params).id); await requireMachineAccess(user, id); const input = await request.json(); if (isPumpDemo(user) && (input.assetCode !== waterPump.assetCode || input.name !== waterPump.name || input.model !== waterPump.model)) return NextResponse.json({ error: "The demo pump identity is fixed." }, { status: 409 }); const machine = await machines.update(id, input); if (!machine) return NextResponse.json({ error: "Machine not found." }, { status: 404 }); return NextResponse.json({ machine: jsonId(machine) }); } catch (e) { return apiError(e); } }
export async function DELETE(_: Request, { params }: Ctx) { try { const user = await requireUser(); if (!isPrivilegedManager(user.role)) return NextResponse.json({ error: "Corporate owner or admin access required." }, { status: 403 }); const id = requireId((await params).id); await requireMachineAccess(user, id); if (isPumpDemo(user)) return NextResponse.json({ error: "The demo pump cannot be archived." }, { status: 409 }); const result = await machines.archive(id); return new NextResponse(null, { status: result.matchedCount ? 204 : 404 }); } catch (e) { return apiError(e); } }
```

5. `src/app/api/documents/route.ts` line 50:
Target:
```ts
    if (user.role !== "admin") throw new ApiError(403, "Admin access required.");
```
Replacement:
```ts
    if (user.role !== "admin" && user.role !== "corporate_owner") throw new ApiError(403, "Corporate owner or admin access required.");
```

6. `src/app/api/technicians/route.ts` (lines 1–6):
Target:
```ts
import { NextResponse } from "next/server";
import { technicians } from "@/lib/repositories";
import { apiError, jsonId, requireUser } from "@/lib/api";
export const runtime = "nodejs";
export async function GET() { try { await requireUser(); return NextResponse.json({ technicians: (await technicians.list()).map(jsonId) }); } catch (e) { return apiError(e); } }
export async function POST(request: Request) { try { const user = await requireUser(); if (user.role !== "admin") return NextResponse.json({ error: "Admin access required." }, { status: 403 }); const result = await technicians.create(await request.json()); return NextResponse.json({ technician: jsonId((await technicians.byId(result.insertedId.toHexString()))!) }, { status: 201 }); } catch (e) { return apiError(e); } }
```
Replacement:
```ts
import { ObjectId } from "mongodb";
import { NextResponse } from "next/server";
import { factories, technicians } from "@/lib/repositories";
import { apiError, jsonId, requireUser } from "@/lib/api";
import { getArtureDb } from "@/lib/db";
import { ensureDefaultCorpAndFactory, isPrivilegedManager, technicianScopeForUser } from "@/lib/tenant-scope";

export const runtime = "nodejs";

export async function GET(request: Request) {
  try {
    const user = await requireUser();
    const factoryId = new URL(request.url).searchParams.get("factoryId") ?? undefined;
    const db = await getArtureDb();
    await ensureDefaultCorpAndFactory(db);
    const workers = await technicians.list(technicianScopeForUser(user, factoryId));
    const counts = await db.collection("arture_conversations").aggregate([
      { $match: { "worker.id": { $in: workers.map((w) => w._id!.toHexString()) } } },
      { $group: { _id: "$worker.id", sessionCount: { $sum: 1 }, lastActiveAt: { $max: "$startedAt" } } },
    ]).toArray();
    const byWorker = new Map(counts.map((c) => [String(c._id), { sessionCount: c.sessionCount as number, lastActiveAt: c.lastActiveAt as Date | null }]));
    return NextResponse.json({
      technicians: workers.map((w) => {
        const stats = byWorker.get(w._id!.toHexString());
        return { ...jsonId(w), sessionCount: stats?.sessionCount ?? 0, lastActiveAt: stats?.lastActiveAt?.toISOString?.() ?? null };
      }),
    });
  } catch (e) {
    return apiError(e);
  }
}

export async function POST(request: Request) {
  try {
    const user = await requireUser();
    if (!isPrivilegedManager(user.role)) return NextResponse.json({ error: "Corporate owner or admin access required." }, { status: 403 });
    const body = await request.json();
    const db = await getArtureDb();
    const { corp: defaultCorp, factory: defaultFactory } = await ensureDefaultCorpAndFactory(db);
    const factory = typeof body?.factoryId === "string" && ObjectId.isValid(body.factoryId)
      ? await factories.byId(body.factoryId)
      : defaultFactory;
    const tenant = {
      corporationId: user.corporationId ? new ObjectId(user.corporationId) : (factory?.corporationId ?? defaultCorp._id!),
      corporationCode: user.corporationCode ?? factory?.corporationCode ?? defaultCorp.code,
      factoryId: factory?._id,
      factoryCode: factory?.code,
      factoryName: factory?.name,
    };
    const result = await technicians.create(body, tenant);
    return NextResponse.json({ technician: jsonId((await technicians.byId(result.insertedId.toHexString()))!) }, { status: 201 });
  } catch (e) {
    return apiError(e);
  }
}
```

7. `src/app/api/technicians/[id]/route.ts` (lines 1–5 — add `GET` for Worker Profile page + keep `PATCH`):
Target:
```ts
import { NextResponse } from "next/server";
import { technicians } from "@/lib/repositories";
import { apiError, jsonId, requireId, requireUser } from "@/lib/api";
export const runtime = "nodejs";
export async function PATCH(request: Request, { params }: { params: Promise<{ id: string }> }) { try { const user = await requireUser(); if (user.role !== "admin") return NextResponse.json({ error: "Admin access required." }, { status: 403 }); const technician = await technicians.update(requireId((await params).id), await request.json()); if (!technician) return NextResponse.json({ error: "Technician not found." }, { status: 404 }); return NextResponse.json({ technician: jsonId(technician) }); } catch (e) { return apiError(e); } }
```
Replacement:
```ts
import { NextResponse } from "next/server";
import { maintenanceLogs, technicians } from "@/lib/repositories";
import { apiError, jsonId, requireId, requireUser } from "@/lib/api";
import { getArtureDb } from "@/lib/db";
import { listConversations } from "@/lib/conversations";
import { isPrivilegedManager } from "@/lib/tenant-scope";

export const runtime = "nodejs";
export const dynamic = "force-dynamic";

export async function GET(request: Request, { params }: { params: Promise<{ id: string }> }) {
  try {
    const user = await requireUser();
    const id = requireId((await params).id);
    const worker = await technicians.byId(id);
    if (!worker) return NextResponse.json({ error: "Worker not found." }, { status: 404 });
    if (user.corporationId && worker.corporationId && worker.corporationId.toHexString() !== user.corporationId) {
      return NextResponse.json({ error: "Worker not found." }, { status: 404 });
    }
    const query = new URL(request.url).searchParams;
    const taskType = query.get("taskType") ?? undefined;
    const factoryId = query.get("factoryId") ?? undefined;
    const sortParam = query.get("sort");
    const sort = sortParam === "oldest" || sortParam === "taskType" ? sortParam : "newest";
    const db = await getArtureDb();
    const [convPage, logs] = await Promise.all([
      listConversations(db, { workerId: id, factoryId, taskType, sort }),
      maintenanceLogs.list({ technicianId: id }),
    ]);
    return NextResponse.json(
      { technician: jsonId(worker), sessions: convPage.sessions, nextCursor: convPage.nextCursor, logs: logs.map(jsonId) },
      { headers: { "Cache-Control": "no-store" } }
    );
  } catch (e) {
    return apiError(e);
  }
}

export async function PATCH(request: Request, { params }: { params: Promise<{ id: string }> }) {
  try {
    const user = await requireUser();
    if (!isPrivilegedManager(user.role)) return NextResponse.json({ error: "Corporate owner or admin access required." }, { status: 403 });
    const technician = await technicians.update(requireId((await params).id), await request.json());
    if (!technician) return NextResponse.json({ error: "Technician not found." }, { status: 404 });
    return NextResponse.json({ technician: jsonId(technician) });
  } catch (e) {
    return apiError(e);
  }
}
```

8. `src/app/api/conversations/route.ts` (lines 1–28):
Target:
```ts
import { NextResponse } from "next/server";
import { ApiError, apiError, requireId, requireUser } from "@/lib/api";
import { getArtureDb } from "@/lib/db";
import { requireMachineAccess } from "@/lib/machine-access";
import { conversationIdPattern, listConversations } from "@/lib/conversations";

export const runtime = "nodejs";
export const dynamic = "force-dynamic";
export async function GET(request: Request) {
  try {
    const user = await requireUser();
    const query = new URL(request.url).searchParams;
    const machineId = requireId(query.get("machineId") ?? "");
    await requireMachineAccess(user, machineId);
    let cursor: { startedAt: Date; id: string } | undefined;
    if (query.has("cursor")) {
      try {
        const encoded = query.get("cursor")!;
        if (encoded.length > 512) throw new Error();
        const value = JSON.parse(Buffer.from(encoded, "base64url").toString());
        const startedAt = new Date(value.startedAt);
        if (!Number.isFinite(startedAt.getTime()) || !conversationIdPattern.test(value.id)) throw new Error();
        cursor = { startedAt, id: value.id };
      } catch { throw new ApiError(400, "Invalid session cursor."); }
    }
    return NextResponse.json(await listConversations(await getArtureDb(), machineId, cursor), { headers: { "Cache-Control": "no-store" } });
  } catch (error) { return apiError(error); }
}
```
Replacement:
```ts
import { NextResponse } from "next/server";
import { ApiError, apiError, requireId, requireUser } from "@/lib/api";
import { getArtureDb } from "@/lib/db";
import { requireMachineAccess } from "@/lib/machine-access";
import { conversationIdPattern, listConversations } from "@/lib/conversations";
import { machines } from "@/lib/repositories";
import { machineScopeForUser } from "@/lib/tenant-scope";

export const runtime = "nodejs";
export const dynamic = "force-dynamic";
export async function GET(request: Request) {
  try {
    const user = await requireUser();
    const query = new URL(request.url).searchParams;
    const rawMachineId = query.get("machineId");
    const workerId = query.get("workerId") ? requireId(query.get("workerId")!) : undefined;
    const factoryId = query.get("factoryId") ? requireId(query.get("factoryId")!) : undefined;
    const taskType = query.get("taskType") ?? undefined;
    const sortParam = query.get("sort");
    const sort = sortParam === "oldest" || sortParam === "worker" || sortParam === "taskType" ? sortParam : "newest";

    let machineId: string | undefined;
    let machineIds: import("mongodb").ObjectId[] | undefined;
    if (rawMachineId) {
      machineId = requireId(rawMachineId);
      await requireMachineAccess(user, machineId);
    } else if (workerId || factoryId) {
      const visible = await machines.list(machineScopeForUser(user, factoryId));
      machineIds = visible.map((m) => m._id!);
    } else {
      throw new ApiError(400, "Provide machineId, workerId, or factoryId.");
    }

    let cursor: { startedAt: Date; id: string } | undefined;
    if (query.has("cursor")) {
      try {
        const encoded = query.get("cursor")!;
        if (encoded.length > 512) throw new Error();
        const value = JSON.parse(Buffer.from(encoded, "base64url").toString());
        const startedAt = new Date(value.startedAt);
        if (!Number.isFinite(startedAt.getTime()) || !conversationIdPattern.test(value.id)) throw new Error();
        cursor = { startedAt, id: value.id };
      } catch { throw new ApiError(400, "Invalid session cursor."); }
    }
    return NextResponse.json(
      await listConversations(await getArtureDb(), { machineId, machineIds, workerId, factoryId, taskType, sort, cursor }),
      { headers: { "Cache-Control": "no-store" } }
    );
  } catch (error) { return apiError(error); }
}
```

9. `src/app/api/dashboard/route.ts` (lines 7–12):
Target:
```ts
export async function GET() {
  try {
    const user = await requireUser();
    return NextResponse.json(await getWorkspaceDashboard(await getArtureDb(), user), { headers: { "Cache-Control": "no-store" } });
  } catch (error) { return apiError(error); }
}
```
Replacement:
```ts
export async function GET(request: Request) {
  try {
    const user = await requireUser();
    const params = new URL(request.url).searchParams;
    const factoryId = params.get("factoryId") || undefined;
    const workerId = params.get("workerId") || undefined;
    return NextResponse.json(await getWorkspaceDashboard(await getArtureDb(), user, { factoryId, workerId }), { headers: { "Cache-Control": "no-store" } });
  } catch (error) { return apiError(error); }
}
```

---

### PHASE 2: `arture-appsite` Frontend UI (Corporate Login, Factory/Worker Sorting & Filtering, Machine `Worker - Task Type` List, Worker Profile View)

#### Step 2.1 — Update `d:\ThisPC\Documents\ArtureUnity\arture-appsite\src\app\login\page.tsx`
Support `corporate_owner` signup tab option (Corporation Name & Corporation Code) alongside standard operator signup and email/password login (lines 38–55 and 130–145):

Target 1 (lines 38–55):
```tsx
  const handleSubmit = async (event: FormEvent<HTMLFormElement>) => {
    event.preventDefault();
    const form = new FormData(event.currentTarget);
    const email = form.get("email") as string;
    const password = form.get("password") as string;
    const name = form.get("name") as string | null;
    setLoading(true);
    setMessage("");

    try {
      const response = await fetch(tab === "signup" ? "/api/auth/signup" : "/api/auth/login", {
        method: "POST",
        headers: { "content-type": "application/json" },
        body: JSON.stringify(tab === "signup" ? { name, email, password } : { email, password }),
      });
```
Replacement 1:
```tsx
  const [accountRole, setAccountRole] = useState<"corporate_owner" | "technician">("corporate_owner");

  const handleSubmit = async (event: FormEvent<HTMLFormElement>) => {
    event.preventDefault();
    const form = new FormData(event.currentTarget);
    const email = form.get("email") as string;
    const password = form.get("password") as string;
    const name = form.get("name") as string | null;
    const corporationCode = (form.get("corporationCode") as string | null)?.trim() || undefined;
    const corporationName = (form.get("corporationName") as string | null)?.trim() || undefined;
    setLoading(true);
    setMessage("");

    try {
      const response = await fetch(tab === "signup" ? "/api/auth/signup" : "/api/auth/login", {
        method: "POST",
        headers: { "content-type": "application/json" },
        body: JSON.stringify(
          tab === "signup"
            ? { name, email, password, role: accountRole, corporationCode, corporationName }
            : { email, password }
        ),
      });
```

Target 2 (lines 132–140):
```tsx
            <form onSubmit={handleSubmit}>
              {tab === "signup" && (
                <label>
                  Full name
                  <input name="name" type="text" placeholder="e.g. Alex Morgan" required />
                </label>
              )}
```
Replacement 2:
```tsx
            <form onSubmit={handleSubmit}>
              {tab === "signup" && (
                <>
                  <label>
                    Account role
                    <select
                      name="role"
                      value={accountRole}
                      onChange={(event) => setAccountRole(event.target.value as "corporate_owner" | "technician")}
                    >
                      <option value="corporate_owner">Corporate Owner (Manage Factories &amp; Workers)</option>
                      <option value="technician">Field Technician / Operator</option>
                    </select>
                  </label>
                  <label>
                    Full name
                    <input name="name" type="text" placeholder="e.g. Alex Morgan" required />
                  </label>
                  {accountRole === "corporate_owner" && (
                    <>
                      <label>
                        Corporation name
                        <input name="corporationName" type="text" placeholder="e.g. Arture Precision Manufacturing" required />
                      </label>
                      <label>
                        Corporation code
                        <input name="corporationCode" type="text" placeholder="e.g. CORP-ARTURE-MFG" defaultValue="CORP-ARTURE-MFG" required />
                      </label>
                    </>
                  )}
                </>
              )}
```

---

#### Step 2.2 — Update `d:\ThisPC\Documents\ArtureUnity\arture-appsite\src\client\components\workspace-dashboard.tsx`
Pass `factoryId` & `workerId` filter parameters to `/api/dashboard` so corporate owners can filter dashboard stats and activity feed by factory and worker:

Target (lines 10–35):
```tsx
export default function Dashboard({ machines, techs, open, all, viewTechs }: {
  machines: Machine[]; techs: { active: boolean }[]; open: (id: string) => void; all: () => void; viewTechs: () => void;
}) {
  const [data, setData] = useState<DashboardData | null>(null);
  const [message, setMessage] = useState("");
  useEffect(() => {
    let active = true;
    const refresh = async () => {
      try {
        const response = await fetch("/api/dashboard", { cache: "no-store" });
        if (!response.ok) throw new Error("Could not refresh workspace activity.");
        const result: DashboardData = await response.json();
        if (active) { setData(result); setMessage(""); }
      } catch (cause) {
        if (active) setMessage(cause instanceof Error ? cause.message : "Could not load activity.");
      }
    };
    void refresh();
    const timer = window.setInterval(() => void refresh(), 10000);
    return () => { active = false; window.clearInterval(timer); };
  }, []);
```
Replacement:
```tsx
export default function Dashboard({ machines, techs, open, all, viewTechs, factoryId, workerId }: {
  machines: Machine[]; techs: { active: boolean }[]; open: (id: string) => void; all: () => void; viewTechs: () => void;
  factoryId?: string; workerId?: string;
}) {
  const [data, setData] = useState<DashboardData | null>(null);
  const [message, setMessage] = useState("");
  useEffect(() => {
    let active = true;
    const refresh = async () => {
      try {
        const qs = new URLSearchParams();
        if (factoryId) qs.set("factoryId", factoryId);
        if (workerId) qs.set("workerId", workerId);
        const queryStr = qs.toString();
        const response = await fetch(queryStr ? `/api/dashboard?${queryStr}` : "/api/dashboard", { cache: "no-store" });
        if (!response.ok) throw new Error("Could not refresh workspace activity.");
        const result: DashboardData = await response.json();
        if (active) { setData(result); setMessage(""); }
      } catch (cause) {
        if (active) setMessage(cause instanceof Error ? cause.message : "Could not load activity.");
      }
    };
    void refresh();
    const timer = window.setInterval(() => void refresh(), 10000);
    return () => { active = false; window.clearInterval(timer); };
  }, [factoryId, workerId]);
```

---

#### Step 2.3 — Update `d:\ThisPC\Documents\ArtureUnity\arture-appsite\src\client\components\conversation-sessions.tsx`
Support both `machineId` and `workerId` modes, add `taskType` & `sort` controls, display every session header cleanly as **`Worker Name — Task Type`** (or **`Machine Name — Task Type`** on a worker's profile), and show full clickable transcripts/tools/RAG retrieval details:

Target (lines 20–115):
```tsx
export default function ConversationSessions({ machineId }: { machineId: string }) {
  const [sessions, setSessions] = useState<ConversationSummary[]>([]);
  const [selected, setSelected] = useState<string>();
  const [detail, setDetail] = useState<SessionDetail | null>(null);
  const [cursor, setCursor] = useState<string | null>(null);
  const [listMessage, setListMessage] = useState("");
  const [detailMessage, setDetailMessage] = useState("");
  const [loading, setLoading] = useState(true);
  const [busy, setBusy] = useState(false);
  const paged = useRef(false);
  useEffect(() => {
    const controller = new AbortController();
    let fetching = false;
    const refresh = async () => {
      if (fetching) return;
      fetching = true;
      try {
        const page = await read<SessionPage>(`/api/conversations?machineId=${machineId}`, controller.signal);
        if (controller.signal.aborted) return;
        setSessions(previous => [...new Map([...previous, ...page.sessions].map(session => [session.id, session])).values()].sort((a, b) => b.startedAt.localeCompare(a.startedAt) || b.id.localeCompare(a.id)));
        if (!paged.current) setCursor(page.nextCursor);
        setListMessage("");
      } catch { if (!controller.signal.aborted) setListMessage("Could not refresh sessions. Previously loaded records may be out of date."); }
      finally { fetching = false; if (!controller.signal.aborted) setLoading(false); }
    };
    void refresh();
    const timer = window.setInterval(() => void refresh(), 5000);
    return () => { controller.abort(); window.clearInterval(timer); };
  }, [machineId]);
```
Replacement:
```tsx
export default function ConversationSessions({
  machineId,
  workerId,
  factoryId,
  onOpenWorker,
}: {
  machineId?: string;
  workerId?: string;
  factoryId?: string;
  onOpenWorker?: (workerId: string) => void;
}) {
  const [sessions, setSessions] = useState<ConversationSummary[]>([]);
  const [selected, setSelected] = useState<string>();
  const [detail, setDetail] = useState<SessionDetail | null>(null);
  const [cursor, setCursor] = useState<string | null>(null);
  const [taskFilter, setTaskFilter] = useState<string>("all");
  const [sortOrder, setSortOrder] = useState<"newest" | "oldest" | "worker" | "taskType">("newest");
  const [listMessage, setListMessage] = useState("");
  const [detailMessage, setDetailMessage] = useState("");
  const [loading, setLoading] = useState(true);
  const [busy, setBusy] = useState(false);
  const paged = useRef(false);

  const buildQuery = (nextCursor?: string | null) => {
    const qs = new URLSearchParams();
    if (machineId) qs.set("machineId", machineId);
    if (workerId) qs.set("workerId", workerId);
    if (factoryId) qs.set("factoryId", factoryId);
    if (taskFilter !== "all") qs.set("taskType", taskFilter);
    qs.set("sort", sortOrder);
    if (nextCursor) qs.set("cursor", nextCursor);
    return `/api/conversations?${qs.toString()}`;
  };

  useEffect(() => {
    const controller = new AbortController();
    let fetching = false;
    setSessions([]);
    paged.current = false;
    setLoading(true);
    const refresh = async () => {
      if (fetching) return;
      fetching = true;
      try {
        const page = await read<SessionPage>(buildQuery(), controller.signal);
        if (controller.signal.aborted) return;
        setSessions(previous => [...new Map([...previous, ...page.sessions].map(session => [session.id, session])).values()]);
        if (!paged.current) setCursor(page.nextCursor);
        setListMessage("");
      } catch { if (!controller.signal.aborted) setListMessage("Could not refresh sessions. Previously loaded records may be out of date."); }
      finally { fetching = false; if (!controller.signal.aborted) setLoading(false); }
    };
    void refresh();
    const timer = window.setInterval(() => void refresh(), 5000);
    return () => { controller.abort(); window.clearInterval(timer); };
  // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [machineId, workerId, factoryId, taskFilter, sortOrder]);
```

And update lines 94–112 of `src/client/components/conversation-sessions.tsx`:

Target:
```tsx
  return <section className="detail-panel" aria-label="Conversation sessions">
    <div style={{ display: "flex", justifyContent: "space-between", gap: 12, flexWrap: "wrap", marginBottom: 12 }}>
      <div><p className="eyebrow">APP CONVERSATIONS</p><h3 style={{ margin: "6px 0" }}>Voice Sessions</h3></div>
      <span style={{ fontSize: 12, color: "#64748b" }}>Saved history · refreshes every 5s</span>
    </div>
    <p style={{ color: "#64748b", fontSize: 13 }}>Review transcripts and AR tool results. Worker names appear only after a directory match; unmatched sessions stay unassigned. Audio recordings are not stored.</p>
    {listMessage && <p role="alert" style={{ color: "#b91c1c" }}>{listMessage}</p>}
    {loading && <p>Loading sessions…</p>}
    {!loading && !sessions.length && !listMessage && <p>No app sessions recorded yet. Start a conversation in Unity to create one.</p>}
    <div style={{ display: "grid", gap: 10 }}>
      {sessions.map(session => <button key={session.id} onClick={() => setSelected(session.id)} aria-pressed={selected === session.id} style={{ textAlign: "left", padding: 14, borderRadius: 10, border: `1px solid ${selected === session.id ? "#f97316" : "#e2e8f0"}`, background: selected === session.id ? "#fff7ed" : "#f8fafc" }}>
        <div style={{ display: "flex", justifyContent: "space-between", gap: 8, flexWrap: "wrap" }}><b>{session.worker?.name ?? "Unassigned"}</b><Badge status={session.status} /></div>
        <div style={{ color: "#64748b", fontSize: 12, marginTop: 6 }}>{new Date(session.startedAt).toLocaleString()} · {duration(session.durationSeconds)}</div>
        <div style={{ fontSize: 12, marginTop: 6 }}>{session.transcriptCount} transcript entries · {session.toolCount} tool calls</div>
      </button>)}
    </div>
```
Replacement:
```tsx
  return <section className="detail-panel" aria-label="Conversation sessions">
    <div style={{ display: "flex", justifyContent: "space-between", gap: 12, flexWrap: "wrap", marginBottom: 12 }}>
      <div><p className="eyebrow">APP CONVERSATIONS</p><h3 style={{ margin: "6px 0" }}>Work &amp; Voice Sessions</h3></div>
      <div style={{ display: "flex", gap: 8, flexWrap: "wrap", alignItems: "center" }}>
        <select aria-label="Filter by task type" value={taskFilter} onChange={(e) => setTaskFilter(e.target.value)} style={{ padding: "6px 10px", borderRadius: 8, border: "1px solid #cbd5e1", fontSize: 12 }}>
          <option value="all">All Task Types</option>
          <option value="Education">Education</option>
          <option value="Maintenance">Maintenance</option>
          <option value="Operation">Operation</option>
          <option value="Inspection">Inspection</option>
          <option value="Troubleshooting">Troubleshooting</option>
          <option value="General">General</option>
        </select>
        <select aria-label="Sort sessions" value={sortOrder} onChange={(e) => setSortOrder(e.target.value as "newest" | "oldest" | "worker" | "taskType")} style={{ padding: "6px 10px", borderRadius: 8, border: "1px solid #cbd5e1", fontSize: 12 }}>
          <option value="newest">Newest First</option>
          <option value="oldest">Oldest First</option>
          <option value="worker">Sort by Worker</option>
          <option value="taskType">Sort by Task Type</option>
        </select>
      </div>
    </div>
    <p style={{ color: "#64748b", fontSize: 13 }}>Click any <b>Worker — Task Type</b> session entry to inspect the full transcript, AR actions, and manual lookups.</p>
    {listMessage && <p role="alert" style={{ color: "#b91c1c" }}>{listMessage}</p>}
    {loading && <p>Loading sessions…</p>}
    {!loading && !sessions.length && !listMessage && <p>No app sessions recorded yet. Start a conversation in Unity to create one.</p>}
    <div style={{ display: "grid", gap: 10 }}>
      {sessions.map(session => {
        const title = workerId
          ? `${session.machineName} — ${session.taskType || "Maintenance"}`
          : `${session.worker?.name ?? "Unassigned"} — ${session.taskType || "Maintenance"}`;
        return (
          <div key={session.id} style={{ padding: 14, borderRadius: 10, border: `1px solid ${selected === session.id ? "#f97316" : "#e2e8f0"}`, background: selected === session.id ? "#fff7ed" : "#f8fafc" }}>
            <button onClick={() => setSelected(session.id)} aria-pressed={selected === session.id} style={{ width: "100%", textAlign: "left", background: "transparent", border: 0, padding: 0, cursor: "pointer" }}>
              <div style={{ display: "flex", justifyContent: "space-between", gap: 8, flexWrap: "wrap" }}>
                <b>{title}</b>
                <Badge status={session.status} />
              </div>
              <div style={{ color: "#64748b", fontSize: 12, marginTop: 6 }}>
                {new Date(session.startedAt).toLocaleString()} · {duration(session.durationSeconds)}
                {session.factoryName ? ` · ${session.factoryName}` : ""}
              </div>
              <div style={{ fontSize: 12, marginTop: 6 }}>
                {session.transcriptCount} transcript entries · {session.toolCount} tool calls · {session.source === "direct" ? "Direct sync" : "Relay"}
              </div>
            </button>
            {onOpenWorker && session.worker?.id && !workerId && (
              <button
                type="button"
                onClick={() => onOpenWorker(session.worker!.id)}
                style={{ marginTop: 8, fontSize: 12, fontWeight: 700, color: "#ea580c", background: "transparent", border: 0, padding: 0, cursor: "pointer" }}
              >
                Open {session.worker.name} Profile →
              </button>
            )}
          </div>
        );
      })}
    </div>
```
And update line 77 (`loadOlder` inside `conversation-sessions.tsx`) to use `buildQuery(cursor)`:
Target:
```tsx
      const page = await read<SessionPage>(`/api/conversations?machineId=${machineId}&cursor=${encodeURIComponent(cursor)}`);
```
Replacement:
```tsx
      const page = await read<SessionPage>(buildQuery(cursor));
```

---

#### Step 2.4 — Create `d:\ThisPC\Documents\ArtureUnity\arture-appsite\src\client\components\worker-profile.tsx`
```tsx
"use client";

import { useEffect, useState } from "react";
import type { ConversationSummary } from "@/lib/conversation-types";
import ConversationSessions from "./conversation-sessions";

type WorkerDetail = {
  id: string;
  name: string;
  specialty: string;
  phone: string;
  active: boolean;
  factoryName?: string;
  factoryCode?: string;
  corporationCode?: string;
};

type WorkerLog = {
  id: string;
  machineId: string;
  taskType?: string;
  serviceDate: string;
  minutesSpent: number;
  notes: string;
};

export default function WorkerProfileView({
  workerId,
  back,
  onOpenMachine,
}: {
  workerId: string;
  back: () => void;
  onOpenMachine: (machineId: string) => void;
}) {
  const [worker, setWorker] = useState<WorkerDetail | null>(null);
  const [logs, setLogs] = useState<WorkerLog[]>([]);
  const [sessionCount, setSessionCount] = useState(0);
  const [error, setError] = useState("");

  useEffect(() => {
    let active = true;
    fetch(`/api/technicians/${workerId}`, { cache: "no-store" })
      .then(async (res) => {
        const body = await res.json().catch(() => ({}));
        if (!res.ok) throw new Error(body.error || "Could not load worker profile.");
        if (!active) return;
        setWorker(body.technician);
        setLogs(body.logs ?? []);
        setSessionCount(((body.sessions as ConversationSummary[] | undefined) ?? []).length);
      })
      .catch((cause) => {
        if (active) setError(cause instanceof Error ? cause.message : "Failed to load worker profile.");
      });
    return () => { active = false; };
  }, [workerId]);

  return (
    <div className="page">
      <button className="detail-back-btn" onClick={back}>
        <span>&larr;</span>
        <span>Back to Workers</span>
      </button>

      {error && <p role="alert" style={{ color: "#b91c1c", fontSize: 13 }}>{error}</p>}

      {worker && (
        <div className="detail-header-card">
          <div>
            <p className="eyebrow">
              {worker.corporationCode ?? "CORPORATE"} {worker.factoryName ? `· ${worker.factoryName} (${worker.factoryCode})` : ""}
            </p>
            <h1 style={{ margin: "4px 0 8px 0", fontSize: 32, fontWeight: 800 }}>{worker.name}</h1>
            <p style={{ margin: 0, color: "#64748b", fontSize: 14 }}>
              Specialty: <b>{worker.specialty}</b> &middot; Phone: <b>{worker.phone}</b> &middot; {sessionCount} recorded sessions
            </p>
          </div>
          <span className={`expert-status-badge ${worker.active ? "active" : "offline"}`}>
            {worker.active ? "● Active" : "● Inactive"}
          </span>
        </div>
      )}

      <ConversationSessions workerId={workerId} />

      <section className="detail-panel" style={{ marginTop: 20 }}>
        <div style={{ display: "flex", alignItems: "center", justifyContent: "space-between", marginBottom: 14 }}>
          <h3 style={{ margin: 0, fontSize: 18, fontWeight: 800 }}>Completed Maintenance &amp; Task Events</h3>
          <span style={{ fontSize: 12, color: "#64748b", fontWeight: 700 }}>{logs.length} Events</span>
        </div>
        {logs.length ? (
          <div style={{ display: "flex", flexDirection: "column", gap: 10 }}>
            {logs.map((entry) => (
              <article key={entry.id} className="attention-card-item">
                <div>
                  <div style={{ display: "flex", alignItems: "center", gap: 10 }}>
                    <b>{entry.taskType ?? "Maintenance"}</b>
                    <span style={{ fontSize: 12, color: "#64748b" }}>
                      {new Date(entry.serviceDate).toLocaleDateString()} &middot; {entry.minutesSpent} mins
                    </span>
                  </div>
                  <p style={{ margin: "6px 0 0 0", fontSize: 13, color: "#334155" }}>{entry.notes}</p>
                </div>
                <button className="btn-secondary" onClick={() => onOpenMachine(entry.machineId)}>Open Machine</button>
              </article>
            ))}
          </div>
        ) : (
          <p style={{ color: "#64748b", fontSize: 13 }}>No manual maintenance logs recorded for this worker yet.</p>
        )}
      </section>
    </div>
  );
}
```

---

#### Step 2.5 — Update `d:\ThisPC\Documents\ArtureUnity\arture-appsite\src\app\workspace\page.tsx`
Wire Factories, Worker Filter/Sort, Clickable Worker Profile navigation, and `taskType` selector on `LogForm`:

1. Lines 1–17 (Imports & Types):
Target:
```tsx
import DocumentKnowledge from "@/client/components/document-knowledge";
import ConversationSessions from "@/client/components/conversation-sessions";
import Dashboard from "@/client/components/workspace-dashboard";
import { AppConnectionsProvider, AppConnectionStatus } from "@/client/components/app-connection-status";
import { isPumpDemo, isGuest } from "@/lib/demo-machine";
import { useRouter } from "next/navigation";

type Status = "operational" | "service_due" | "offline";
type Machine = { id: string; assetCode: string; name: string; model: string; location: string; status: Status };
type Tech = { id: string; name: string; specialty: string; phone: string; active: boolean };
type User = { email?: string; id: string; name: string; role: "admin" | "technician" };
type ServiceLog = { id: string; technicianName: string; serviceDate: string; minutesSpent: number; notes: string };
```
Replacement:
```tsx
import DocumentKnowledge from "@/client/components/document-knowledge";
import ConversationSessions from "@/client/components/conversation-sessions";
import Dashboard from "@/client/components/workspace-dashboard";
import WorkerProfileView from "@/client/components/worker-profile";
import { AppConnectionsProvider, AppConnectionStatus } from "@/client/components/app-connection-status";
import { isPumpDemo, isGuest } from "@/lib/demo-machine";
import { isPrivilegedManager } from "@/lib/tenant-scope";
import { useRouter } from "next/navigation";

type Status = "operational" | "service_due" | "offline";
type Factory = { id: string; code: string; name: string; location: string; corporationCode?: string };
type Machine = { id: string; assetCode: string; name: string; model: string; location: string; status: Status; factoryId?: string; factoryName?: string; factoryCode?: string };
type Tech = { id: string; name: string; specialty: string; phone: string; active: boolean; factoryId?: string; factoryName?: string; sessionCount?: number };
type User = { email?: string; id: string; name: string; role: "admin" | "corporate_owner" | "technician"; demoAccount?: boolean; corporationCode?: string; corporationName?: string };
type ServiceLog = { id: string; technicianName: string; taskType?: string; serviceDate: string; minutesSpent: number; notes: string };
```

2. Lines 45–98 (State, Filtering, Fetching `factories` + `machines` + `techs` with factory/worker filters):
Target:
```tsx
  const [machines, setMachines] = useState<Machine[]>([]);
  const [techs, setTechs] = useState<Tech[]>([]);
  const [view, setView] = useState<"dashboard" | "machines" | "technicians" | "detail">("dashboard");
  const [selected, setSelected] = useState<string>();
  const [modal, setModal] = useState<"machine" | "tech" | "log" | null>(null);
  const [query, setQuery] = useState("");
  const [statusFilter, setStatusFilter] = useState<"all" | Status>("all");
  const [viewMode, setViewMode] = useState<"grid" | "table">("grid");
  const [error, setError] = useState("");
  const [serviceVersion, setServiceVersion] = useState(0);

  const filtered = useMemo(() => {
    return machines.filter((machine) => {
      const matchesQuery = `${machine.name} ${machine.assetCode} ${machine.location} ${machine.model}`
        .toLowerCase()
        .includes(query.toLowerCase());
      const matchesStatus = statusFilter === "all" || machine.status === statusFilter;
      return matchesQuery && matchesStatus;
    });
  }, [machines, query, statusFilter]);

  const machine = machines.find((item) => item.id === selected);

  const load = useCallback(async () => {
    try {
      setError("");
      const session = await api<{ user: User | null }>("/api/auth/session");
      if (!session.user) {
        try { sessionStorage.removeItem("arture_user"); } catch {}
        setUser(null);
        router.replace("/login");
        return;
      }
      setUser(session.user);
      try {
        sessionStorage.setItem("arture_user", JSON.stringify(session.user));
      } catch {}

      // Fetch operational data in parallel without blocking user view
      const [machineResult, technicianResult] = await Promise.all([
        api<{ machines: Machine[] }>("/api/machines"),
        api<{ technicians: Tech[] }>("/api/technicians")
      ]);
      setMachines(machineResult.machines);
      setTechs(technicianResult.technicians);
    } catch (cause) {
      setError(cause instanceof Error ? cause.message : "Could not load Arture.");
    }
  }, [router]);
```
Replacement:
```tsx
  const [factoriesList, setFactoriesList] = useState<Factory[]>([]);
  const [machines, setMachines] = useState<Machine[]>([]);
  const [techs, setTechs] = useState<Tech[]>([]);
  const [view, setView] = useState<"dashboard" | "machines" | "technicians" | "detail" | "worker">("dashboard");
  const [selected, setSelected] = useState<string>();
  const [selectedWorkerId, setSelectedWorkerId] = useState<string>();
  const [factoryFilter, setFactoryFilter] = useState<string>("");
  const [workerFilter, setWorkerFilter] = useState<string>("");
  const [modal, setModal] = useState<"machine" | "tech" | "log" | "factory" | null>(null);
  const [query, setQuery] = useState("");
  const [statusFilter, setStatusFilter] = useState<"all" | Status>("all");
  const [viewMode, setViewMode] = useState<"grid" | "table">("grid");
  const [error, setError] = useState("");
  const [serviceVersion, setServiceVersion] = useState(0);

  const filtered = useMemo(() => {
    return machines.filter((machine) => {
      const matchesQuery = `${machine.name} ${machine.assetCode} ${machine.location} ${machine.model} ${machine.factoryName ?? ""}`
        .toLowerCase()
        .includes(query.toLowerCase());
      const matchesStatus = statusFilter === "all" || machine.status === statusFilter;
      const matchesFactory = !factoryFilter || machine.factoryId === factoryFilter;
      return matchesQuery && matchesStatus && matchesFactory;
    });
  }, [machines, query, statusFilter, factoryFilter]);

  const filteredTechs = useMemo(() => {
    return techs.filter((t) => !factoryFilter || t.factoryId === factoryFilter);
  }, [techs, factoryFilter]);

  const machine = machines.find((item) => item.id === selected);

  const load = useCallback(async () => {
    try {
      setError("");
      const session = await api<{ user: User | null }>("/api/auth/session");
      if (!session.user) {
        try { sessionStorage.removeItem("arture_user"); } catch {}
        setUser(null);
        router.replace("/login");
        return;
      }
      setUser(session.user);
      try {
        sessionStorage.setItem("arture_user", JSON.stringify(session.user));
      } catch {}

      const [factoryResult, machineResult, technicianResult] = await Promise.all([
        api<{ factories: Factory[] }>("/api/factories"),
        api<{ machines: Machine[] }>("/api/machines"),
        api<{ technicians: Tech[] }>("/api/technicians"),
      ]);
      setFactoriesList(factoryResult.factories);
      setMachines(machineResult.machines);
      setTechs(technicianResult.technicians);
    } catch (cause) {
      setError(cause instanceof Error ? cause.message : "Could not load Arture.");
    }
  }, [router]);
```

3. Lines 99–165 (`openDetail`, `openWorker`, `createFactory`, `createMachine`, `createTechnician`, `logService`):
Target:
```tsx
  const openDetail = (id: string) => {
    setSelected(id);
    setView("detail");
  };

  const createMachine = async (event: FormEvent<HTMLFormElement>) => {
    event.preventDefault();
    const form = new FormData(event.currentTarget);
    try {
      const result = await api<{ machine: Machine }>("/api/machines", {
        method: "POST",
        body: JSON.stringify({
          assetCode: form.get("assetCode"),
          name: form.get("name"),
          model: form.get("model"),
          location: form.get("location"),
          status: "operational"
        })
      });
      setMachines((current) => [result.machine, ...current]);
      setModal(null);
    } catch (cause) {
      setError(cause instanceof Error ? cause.message : "Could not save machine.");
    }
  };

  const createTechnician = async (event: FormEvent<HTMLFormElement>) => {
    event.preventDefault();
    const form = new FormData(event.currentTarget);
    try {
      const result = await api<{ technician: Tech }>("/api/technicians", {
        method: "POST",
        body: JSON.stringify({
          name: form.get("name"),
          specialty: form.get("specialty"),
          phone: form.get("phone"),
          active: true
        })
      });
      setTechs((current) => [...current, result.technician]);
      setModal(null);
    } catch (cause) {
      setError(cause instanceof Error ? cause.message : "Could not save technician.");
    }
  };

  const logService = async (event: FormEvent<HTMLFormElement>) => {
    event.preventDefault();
    if (!machine) return;
    const form = new FormData(event.currentTarget);
    try {
      await api("/api/maintenance", {
        method: "POST",
        body: JSON.stringify({
          machineId: machine.id,
          technicianId: form.get("technicianId"),
          serviceDate: form.get("serviceDate"),
          minutesSpent: Number(form.get("minutesSpent")),
          notes: form.get("notes")
        })
      });
      setServiceVersion((version) => version + 1);
      setModal(null);
    } catch (cause) {
      setError(cause instanceof Error ? cause.message : "Could not save service log.");
    }
  };
```
Replacement:
```tsx
  const openDetail = (id: string) => {
    setSelected(id);
    setView("detail");
  };

  const openWorker = (id: string) => {
    setSelectedWorkerId(id);
    setView("worker");
  };

  const createFactory = async (event: FormEvent<HTMLFormElement>) => {
    event.preventDefault();
    const form = new FormData(event.currentTarget);
    try {
      const result = await api<{ factory: Factory }>("/api/factories", {
        method: "POST",
        body: JSON.stringify({
          code: form.get("code"),
          name: form.get("name"),
          location: form.get("location"),
        })
      });
      setFactoriesList((current) => [...current, result.factory]);
      setModal(null);
    } catch (cause) {
      setError(cause instanceof Error ? cause.message : "Could not save factory.");
    }
  };

  const createMachine = async (event: FormEvent<HTMLFormElement>) => {
    event.preventDefault();
    const form = new FormData(event.currentTarget);
    try {
      const result = await api<{ machine: Machine }>("/api/machines", {
        method: "POST",
        body: JSON.stringify({
          assetCode: form.get("assetCode"),
          name: form.get("name"),
          model: form.get("model"),
          location: form.get("location"),
          factoryId: (form.get("factoryId") as string) || undefined,
          status: "operational"
        })
      });
      setMachines((current) => [result.machine, ...current]);
      setModal(null);
    } catch (cause) {
      setError(cause instanceof Error ? cause.message : "Could not save machine.");
    }
  };

  const createTechnician = async (event: FormEvent<HTMLFormElement>) => {
    event.preventDefault();
    const form = new FormData(event.currentTarget);
    try {
      const result = await api<{ technician: Tech }>("/api/technicians", {
        method: "POST",
        body: JSON.stringify({
          name: form.get("name"),
          specialty: form.get("specialty"),
          phone: form.get("phone"),
          factoryId: (form.get("factoryId") as string) || undefined,
          active: true
        })
      });
      setTechs((current) => [...current, result.technician]);
      setModal(null);
    } catch (cause) {
      setError(cause instanceof Error ? cause.message : "Could not save technician.");
    }
  };

  const logService = async (event: FormEvent<HTMLFormElement>) => {
    event.preventDefault();
    if (!machine) return;
    const form = new FormData(event.currentTarget);
    try {
      await api("/api/maintenance", {
        method: "POST",
        body: JSON.stringify({
          machineId: machine.id,
          technicianId: form.get("technicianId"),
          taskType: form.get("taskType") || "Maintenance",
          serviceDate: form.get("serviceDate"),
          minutesSpent: Number(form.get("minutesSpent")),
          notes: form.get("notes")
        })
      });
      setServiceVersion((version) => version + 1);
      setModal(null);
    } catch (cause) {
      setError(cause instanceof Error ? cause.message : "Could not save service log.");
    }
  };
```

4. Lines 229–315 (Tenant filter bar + View routing + NavigationRail prop typing + Forms):
Target:
```tsx
        {/* View Router */}
        {view === "dashboard" && (
          <Dashboard
            machines={machines}
            techs={techs}
            open={openDetail}
            all={() => setView("machines")}
            viewTechs={() => setView("technicians")}
          />
        )}

        {view === "machines" && (
          <MachinesView
            machines={machines}
            filtered={filtered}
            query={query}
            setQuery={setQuery}
            statusFilter={statusFilter}
            setStatusFilter={setStatusFilter}
            viewMode={viewMode}
            setViewMode={setViewMode}
            open={openDetail}
            add={() => setModal("machine")}
            admin={user.role === "admin" && !isPumpDemo(user)}
            readOnly={isGuest(user)}
            onQuickLog={(m) => {
              setSelected(m.id);
              setModal("log");
            }}
          />
        )}

        {view === "technicians" && (
          <TechsView
            techs={techs}
            add={() => setModal("tech")}
            admin={user.role === "admin"}
          />
        )}

        {view === "detail" && machine && (
          <DetailView
            machine={machine}
            techs={techs}
            refreshKey={serviceVersion}
            readOnly={isGuest(user)}
            back={() => setView("machines")}
            log={() => setModal("log")}
          />
        )}
      </section>

      {/* Modals */}
      {modal === "machine" && (
        <MachineForm close={() => setModal(null)} submit={createMachine} />
      )}
      {modal === "tech" && (
        <TechForm close={() => setModal(null)} submit={createTechnician} />
      )}
      {modal === "log" && (
        <LogForm
          techs={techs}
          targetMachineName={machine?.name}
          close={() => setModal(null)}
          submit={logService}
        />
      )}
    </main>
    </AppConnectionsProvider>
  );
}

/* =======================================================
   CLEAN ICON-ONLY CENTERED BUTTON-BASED SIDE PANEL
   ======================================================= */
function NavigationRail({
  currentView,
  onSelect,
  onSignOut,
  user
}: {
  currentView: "dashboard" | "machines" | "technicians" | "detail";
  onSelect: (view: "dashboard" | "machines" | "technicians") => void;
  onSignOut: () => void;
  user: User;
}) {
```
Replacement:
```tsx
        {!isPumpDemo(user) && (
          <div style={{ display: "flex", gap: 10, flexWrap: "wrap", alignItems: "center", margin: "16px 32px 0", padding: "12px 16px", background: "#ffffff", border: "1px solid #e2e8f0", borderRadius: 12 }}>
            <span style={{ fontSize: 12, fontWeight: 700, color: "#475569" }}>
              {user.corporationName || user.corporationCode || "Corporate Operations"}
            </span>
            <select aria-label="Filter by factory" value={factoryFilter} onChange={(e) => setFactoryFilter(e.target.value)} style={{ padding: "6px 10px", borderRadius: 8, border: "1px solid #cbd5e1", fontSize: 13 }}>
              <option value="">All Factories ({factoriesList.length})</option>
              {factoriesList.map((f) => (
                <option key={f.id} value={f.id}>{f.name} ({f.code})</option>
              ))}
            </select>
            <select aria-label="Filter by worker" value={workerFilter} onChange={(e) => setWorkerFilter(e.target.value)} style={{ padding: "6px 10px", borderRadius: 8, border: "1px solid #cbd5e1", fontSize: 13 }}>
              <option value="">All Workers ({filteredTechs.length})</option>
              {filteredTechs.map((t) => (
                <option key={t.id} value={t.id}>{t.name}</option>
              ))}
            </select>
            {isPrivilegedManager(user.role) && (
              <button type="button" className="btn-secondary" style={{ fontSize: 12, padding: "6px 12px" }} onClick={() => setModal("factory")}>
                + Add Factory
              </button>
            )}
          </div>
        )}

        {/* View Router */}
        {view === "dashboard" && (
          <Dashboard
            machines={filtered}
            techs={filteredTechs}
            open={openDetail}
            all={() => setView("machines")}
            viewTechs={() => setView("technicians")}
            factoryId={factoryFilter || undefined}
            workerId={workerFilter || undefined}
          />
        )}

        {view === "machines" && (
          <MachinesView
            machines={machines}
            filtered={filtered}
            query={query}
            setQuery={setQuery}
            statusFilter={statusFilter}
            setStatusFilter={setStatusFilter}
            viewMode={viewMode}
            setViewMode={setViewMode}
            open={openDetail}
            add={() => setModal("machine")}
            admin={isPrivilegedManager(user.role) && !isPumpDemo(user)}
            readOnly={isGuest(user)}
            onQuickLog={(m) => {
              setSelected(m.id);
              setModal("log");
            }}
          />
        )}

        {view === "technicians" && (
          <TechsView
            techs={filteredTechs}
            add={() => setModal("tech")}
            openWorker={openWorker}
            admin={isPrivilegedManager(user.role)}
          />
        )}

        {view === "worker" && selectedWorkerId && (
          <WorkerProfileView
            workerId={selectedWorkerId}
            back={() => setView("technicians")}
            onOpenMachine={openDetail}
          />
        )}

        {view === "detail" && machine && (
          <DetailView
            machine={machine}
            techs={techs}
            refreshKey={serviceVersion}
            readOnly={isGuest(user)}
            back={() => setView("machines")}
            log={() => setModal("log")}
            onOpenWorker={openWorker}
          />
        )}
      </section>

      {/* Modals */}
      {modal === "factory" && (
        <FactoryForm close={() => setModal(null)} submit={createFactory} />
      )}
      {modal === "machine" && (
        <MachineForm factories={factoriesList} close={() => setModal(null)} submit={createMachine} />
      )}
      {modal === "tech" && (
        <TechForm factories={factoriesList} close={() => setModal(null)} submit={createTechnician} />
      )}
      {modal === "log" && (
        <LogForm
          techs={techs}
          targetMachineName={machine?.name}
          close={() => setModal(null)}
          submit={logService}
        />
      )}
    </main>
    </AppConnectionsProvider>
  );
}

/* =======================================================
   CLEAN ICON-ONLY CENTERED BUTTON-BASED SIDE PANEL
   ======================================================= */
function NavigationRail({
  currentView,
  onSelect,
  onSignOut,
  user
}: {
  currentView: "dashboard" | "machines" | "technicians" | "detail" | "worker";
  onSelect: (view: "dashboard" | "machines" | "technicians") => void;
  onSignOut: () => void;
  user: User;
}) {
```

5. Update `TechsView` & `DetailView` & `FactoryForm` / `MachineForm` / `TechForm` / `LogForm` in `src/app/workspace/page.tsx`:

Target `TechsView` + `DetailView` header/sessions (lines 680–825):
```tsx
function TechsView({
  techs,
  add,
  admin
}: {
  techs: Tech[];
  add: () => void;
  admin: boolean;
}) {
  return (
    <div className="page">
      <div className="page-head">
        <div>
          <p className="eyebrow">REGISTERED WORKERS</p>
          <h1>Workers</h1>
          <p className="lede">
            Registered workers and their contact details. Active status reflects the worker record; live availability is not tracked.
          </p>
        </div>
        {admin && (
          <button className="btn-primary btn-orange" onClick={add}>
            <PlusIcon />
            <span>Add Expert Specialist</span>
          </button>
        )}
      </div>

      <div className="tech-grid">
        {techs.map((tech) => (
          <article className="expert-card" key={tech.id}>
            <div className="expert-card-top">
              <div className="expert-avatar-wrap">
                {tech.name.split(" ").map((n) => n[0]).join("")}
              </div>
              <span className={`expert-status-badge ${tech.active ? "active" : "offline"}`}>
                ● {tech.active ? "Active" : "Inactive"}
              </span>
            </div>

            <div>
              <h3 className="expert-name">{tech.name}</h3>
              <p className="expert-specialty">{tech.specialty}</p>
            </div>

            <a className="expert-contact-btn" href={`tel:${tech.phone}`}>
              <span>📞</span>
              <span>Direct Link: {tech.phone}</span>
            </a>
          </article>
        ))}
      </div>
    </div>
  );
}

/* =======================================================
   DETAIL VIEW (SYSTEM 3D TWIN, MANUALS & SERVICE TIMELINE)
   ======================================================= */
function DetailView({
  machine,
  techs,
  refreshKey,
  readOnly,
  back,
  log
}: {
  machine: Machine;
  techs: Tech[];
  refreshKey: number;
  readOnly: boolean;
  back: () => void;
  log: () => void;
}) {
```
Replacement:
```tsx
function TechsView({
  techs,
  add,
  openWorker,
  admin
}: {
  techs: Tech[];
  add: () => void;
  openWorker: (id: string) => void;
  admin: boolean;
}) {
  return (
    <div className="page">
      <div className="page-head">
        <div>
          <p className="eyebrow">REGISTERED WORKERS</p>
          <h1>Workers</h1>
          <p className="lede">
            Click any worker to view their work history and full voice/AR session logs.
          </p>
        </div>
        {admin && (
          <button className="btn-primary btn-orange" onClick={add}>
            <PlusIcon />
            <span>Add Worker</span>
          </button>
        )}
      </div>

      <div className="tech-grid">
        {techs.map((tech) => (
          <article className="expert-card" key={tech.id}>
            <div className="expert-card-top">
              <div className="expert-avatar-wrap">
                {tech.name.split(" ").map((n) => n[0]).join("")}
              </div>
              <span className={`expert-status-badge ${tech.active ? "active" : "offline"}`}>
                ● {tech.active ? "Active" : "Inactive"}
              </span>
            </div>

            <div>
              <h3 className="expert-name">{tech.name}</h3>
              <p className="expert-specialty">{tech.specialty}</p>
              <p style={{ fontSize: 12, color: "#64748b", margin: "4px 0 0" }}>
                {tech.factoryName ? `${tech.factoryName} · ` : ""}{tech.sessionCount ?? 0} sessions
              </p>
            </div>

            <div style={{ display: "flex", gap: 8, flexWrap: "wrap", marginTop: 8 }}>
              <button type="button" className="btn-primary" style={{ flex: 1 }} onClick={() => openWorker(tech.id)}>
                View Work &amp; Logs &rarr;
              </button>
              <a className="expert-contact-btn" href={`tel:${tech.phone}`}>
                <span>📞</span>
                <span>{tech.phone}</span>
              </a>
            </div>
          </article>
        ))}
      </div>
    </div>
  );
}

/* =======================================================
   DETAIL VIEW (SYSTEM 3D TWIN, MANUALS & SERVICE TIMELINE)
   ======================================================= */
function DetailView({
  machine,
  techs,
  refreshKey,
  readOnly,
  back,
  log,
  onOpenWorker
}: {
  machine: Machine;
  techs: Tech[];
  refreshKey: number;
  readOnly: boolean;
  back: () => void;
  log: () => void;
  onOpenWorker: (id: string) => void;
}) {
```

Also update line 821 inside `DetailView`:
Target:
```tsx
      <ConversationSessions key={machine.id} machineId={machine.id} />
```
Replacement:
```tsx
      <ConversationSessions key={machine.id} machineId={machine.id} onOpenWorker={onOpenWorker} />
```

And update `MachineForm`, `TechForm`, `LogForm` + add `FactoryForm` in `src/app/workspace/page.tsx` (lines 880–975):
Target:
```tsx
function MachineForm({ close, submit }: { close: () => void; submit: (e: FormEvent<HTMLFormElement>) => void }) {
  return (
    <Dialog title="Add Connected System" close={close}>
      <form onSubmit={submit} className="dialog-form">
        <label>
          Asset Code
          <input name="assetCode" placeholder="e.g. ATR-DEMO-004" required />
        </label>
        <label>
          System Name
          <input name="name" placeholder="e.g. 5-Axis Milling Station" required />
        </label>
        <label>
          Model / Configuration
          <input name="model" placeholder="e.g. Mazak Integrex i-200" required />
        </label>
        <label>
          Plant Location / Bay
          <input name="location" placeholder="e.g. Workshop C, Bay 2" required />
        </label>
        <div className="dialog-actions">
          <button type="button" className="btn-secondary" onClick={close}>Cancel</button>
          <button type="submit" className="btn-primary btn-orange">Save System</button>
        </div>
      </form>
    </Dialog>
  );
}

function TechForm({ close, submit }: { close: () => void; submit: (e: FormEvent<HTMLFormElement>) => void }) {
  return (
    <Dialog title="Add Expert Specialist" close={close}>
      <form onSubmit={submit} className="dialog-form">
        <label>
          Full Name
          <input name="name" placeholder="e.g. David Kumar" required />
        </label>
        <label>
          Technical Specialty
          <input name="specialty" placeholder="e.g. Hydraulic systems, CNC servo alignment" required />
        </label>
        <label>
          Direct Contact Phone
          <input name="phone" placeholder="+91 90000 00004" required />
        </label>
        <div className="dialog-actions">
          <button type="button" className="btn-secondary" onClick={close}>Cancel</button>
          <button type="submit" className="btn-primary btn-orange">Save Specialist</button>
        </div>
      </form>
    </Dialog>
  );
}

function LogForm({
  techs,
  targetMachineName,
  close,
  submit
}: {
  techs: Tech[];
  targetMachineName?: string;
  close: () => void;
  submit: (e: FormEvent<HTMLFormElement>) => void;
}) {
  const active = techs.filter((t) => t.active);
  return (
    <Dialog title={`Document Work Event ${targetMachineName ? `(${targetMachineName})` : ""}`} close={close}>
      <form onSubmit={submit} className="dialog-form">
        <label>
          Assigned Specialist
          <select name="technicianId" required disabled={!active.length}>
            {active.length ? (
              active.map((t) => (
                <option key={t.id} value={t.id}>{t.name} ({t.specialty})</option>
              ))
            ) : (
              <option>No experts currently available</option>
            )}
          </select>
        </label>
        <label>
          Service Date
          <input name="serviceDate" type="date" defaultValue={new Date().toISOString().split("T")[0]} required />
        </label>
```
Replacement:
```tsx
function FactoryForm({ close, submit }: { close: () => void; submit: (e: FormEvent<HTMLFormElement>) => void }) {
  return (
    <Dialog title="Add Factory" close={close}>
      <form onSubmit={submit} className="dialog-form">
        <label>
          Factory Code
          <input name="code" placeholder="e.g. FAC-BLR-02" required />
        </label>
        <label>
          Factory Name
          <input name="name" placeholder="e.g. Bengaluru Assembly Plant 02" required />
        </label>
        <label>
          City / Location
          <input name="location" placeholder="e.g. Bengaluru, IN" required />
        </label>
        <div className="dialog-actions">
          <button type="button" className="btn-secondary" onClick={close}>Cancel</button>
          <button type="submit" className="btn-primary btn-orange">Save Factory</button>
        </div>
      </form>
    </Dialog>
  );
}

function MachineForm({ factories, close, submit }: { factories: Factory[]; close: () => void; submit: (e: FormEvent<HTMLFormElement>) => void }) {
  return (
    <Dialog title="Add Connected System" close={close}>
      <form onSubmit={submit} className="dialog-form">
        {factories.length > 0 && (
          <label>
            Factory
            <select name="factoryId" defaultValue={factories[0].id}>
              {factories.map((f) => (
                <option key={f.id} value={f.id}>{f.name} ({f.code})</option>
              ))}
            </select>
          </label>
        )}
        <label>
          Asset Code
          <input name="assetCode" placeholder="e.g. ATR-DEMO-004" required />
        </label>
        <label>
          System Name
          <input name="name" placeholder="e.g. 5-Axis Milling Station" required />
        </label>
        <label>
          Model / Configuration
          <input name="model" placeholder="e.g. Mazak Integrex i-200" required />
        </label>
        <label>
          Plant Location / Bay
          <input name="location" placeholder="e.g. Workshop C, Bay 2" required />
        </label>
        <div className="dialog-actions">
          <button type="button" className="btn-secondary" onClick={close}>Cancel</button>
          <button type="submit" className="btn-primary btn-orange">Save System</button>
        </div>
      </form>
    </Dialog>
  );
}

function TechForm({ factories, close, submit }: { factories: Factory[]; close: () => void; submit: (e: FormEvent<HTMLFormElement>) => void }) {
  return (
    <Dialog title="Add Worker" close={close}>
      <form onSubmit={submit} className="dialog-form">
        {factories.length > 0 && (
          <label>
            Assigned Factory
            <select name="factoryId" defaultValue={factories[0].id}>
              {factories.map((f) => (
                <option key={f.id} value={f.id}>{f.name} ({f.code})</option>
              ))}
            </select>
          </label>
        )}
        <label>
          Full Name
          <input name="name" placeholder="e.g. David Kumar" required />
        </label>
        <label>
          Technical Specialty
          <input name="specialty" placeholder="e.g. Hydraulic systems, CNC servo alignment" required />
        </label>
        <label>
          Direct Contact Phone
          <input name="phone" placeholder="+91 90000 00004" required />
        </label>
        <div className="dialog-actions">
          <button type="button" className="btn-secondary" onClick={close}>Cancel</button>
          <button type="submit" className="btn-primary btn-orange">Save Worker</button>
        </div>
      </form>
    </Dialog>
  );
}

function LogForm({
  techs,
  targetMachineName,
  close,
  submit
}: {
  techs: Tech[];
  targetMachineName?: string;
  close: () => void;
  submit: (e: FormEvent<HTMLFormElement>) => void;
}) {
  const active = techs.filter((t) => t.active);
  return (
    <Dialog title={`Document Work Event ${targetMachineName ? `(${targetMachineName})` : ""}`} close={close}>
      <form onSubmit={submit} className="dialog-form">
        <label>
          Assigned Worker
          <select name="technicianId" required disabled={!active.length}>
            {active.length ? (
              active.map((t) => (
                <option key={t.id} value={t.id}>{t.name} ({t.specialty})</option>
              ))
            ) : (
              <option>No workers currently available</option>
            )}
          </select>
        </label>
        <label>
          Task Type
          <select name="taskType" defaultValue="Maintenance">
            <option value="Education">Education</option>
            <option value="Maintenance">Maintenance</option>
            <option value="Operation">Operation</option>
            <option value="Inspection">Inspection</option>
            <option value="Troubleshooting">Troubleshooting</option>
          </select>
        </label>
        <label>
          Service Date
          <input name="serviceDate" type="date" defaultValue={new Date().toISOString().split("T")[0]} required />
        </label>
```

Also update line 365 of `workspace/page.tsx` (`NavigationRail` active state for `"worker"` view):
Target:
```tsx
        <button
          className={`rail-nav-btn ${currentView === "technicians" ? "nav-active" : ""}`}
```
Replacement:
```tsx
        <button
          className={`rail-nav-btn ${currentView === "technicians" || currentView === "worker" ? "nav-active" : ""}`}
```

---

### PHASE 3: `arture-appsite` Multi-Tenant + Serverless Ingest Test Suite

#### Step 3.1 — Create `d:\ThisPC\Documents\ArtureUnity\arture-appsite\tests\multi-tenant-ingest.test.ts`
```ts
import assert from "node:assert/strict";
import test from "node:test";
import { randomUUID } from "node:crypto";
import { MongoMemoryServer } from "mongodb-memory-server";
import { MongoClient } from "mongodb";
import { existsSync } from "node:fs";
import { resolve } from "node:path";
import { closeArtureDb } from "../src/lib/db";
import { hashPassword } from "../src/lib/password";
import { ensureDefaultCorpAndFactory } from "../src/lib/tenant-scope";

test("corporate owner scoping, serverless transcript ingest, and worker profile API work end-to-end", { timeout: 120000 }, async () => {
  const localBinary = resolve(".arture-test-mongo/mongod.exe");
  const mongo = await MongoMemoryServer.create({ binary: existsSync(localBinary) ? { systemBinary: localBinary } : undefined });
  process.env.ARTURE_MONGODB_URI = mongo.getUri();
  process.env.ARTURE_MONGODB_DB = "arture_mt_test";
  process.env.ARTURE_ALLOW_SHARED_DATABASE = "true";
  process.env.ARTURE_AUTH_SECRET = "mt-test-secret-value-at-least-32-chars";
  process.env.ARTURE_INGEST_KEY = "test-ingest-secret";
  process.env.ARTURE_DEMO_MODE = "false";

  try {
    const client = new MongoClient(mongo.getUri());
    await client.connect();
    const db = client.db("arture_mt_test");
    await ensureDefaultCorpAndFactory(db);

    const { POST: signupPost } = await import("../src/app/api/auth/signup/route");
    const { POST: ingestPost } = await import("../src/app/api/conversations/ingest/route");
    const { getConversation, listConversations } = await import("../src/lib/conversations");

    // 1. Corporate owner signup creates/binds corporation
    const signupRes = await signupPost(
      new Request("http://localhost/api/auth/signup", {
        method: "POST",
        headers: { "content-type": "application/json" },
        body: JSON.stringify({
          name: "Priya Nair",
          email: "priya@acme-corp.example",
          password: "Corporate-Owner-Test-Password-123!",
          role: "corporate_owner",
          corporationCode: "CORP-ARTURE-MFG",
          corporationName: "Arture Precision Manufacturing",
        }),
      })
    );
    assert.equal(signupRes.status, 201);
    const signupBody = await signupRes.json();
    assert.equal(signupBody.user.role, "corporate_owner");
    assert.equal(signupBody.user.corporationCode, "CORP-ARTURE-MFG");

    // 2. Reject serverless conversation ingest without valid x-arture-ingest-key
    const convId = randomUUID();
    const unauthorizedRes = await ingestPost(
      new Request("http://localhost/api/conversations/ingest", {
        method: "POST",
        headers: { "content-type": "application/json" },
        body: JSON.stringify({ conversationId: convId, assetCode: "ATR-DEMO-PUMP-001", startedAt: new Date().toISOString() }),
      })
    );
    assert.equal(unauthorizedRes.status, 401);

    // 3. Seed Asha Mehta & ingest serverless conversation batch + idempotent replay
    const now = new Date();
    const workerRes = await db.collection("arture_technicians").insertOne({
      name: "Asha Mehta",
      specialty: "Pump Maintenance",
      phone: "+91 90000 00001",
      active: true,
      createdAt: now,
      updatedAt: now,
    });

    const ingestPayload = {
      conversationId: convId,
      assetCode: "ATR-DEMO-PUMP-001",
      model: "gpt-realtime-2.1-mini",
      status: "completed",
      startedAt: now.toISOString(),
      endedAt: new Date(now.getTime() + 45_000).toISOString(),
      corporationCode: "CORP-ARTURE-MFG",
      factoryCode: "FAC-PUNE-01",
      workerPhone: "+91 90000 00001",
      workerName: "Asha Mehta",
      taskType: "Education",
      events: [
        { eventKey: "u:1", sequence: 1, kind: "transcript", occurredAt: now.toISOString(), status: "completed", role: "user", text: "What does the impeller do?" },
        { eventKey: "t:1", sequence: 2, kind: "tool", occurredAt: now.toISOString(), status: "succeeded", name: "Machine_ShowAnswer", callId: "call_1", arguments: { component: "Impeller", apiKey: "secret-should-redact" }, result: { highlighted: true, uiDisplayed: true } },
        { eventKey: "a:1", sequence: 3, kind: "transcript", occurredAt: now.toISOString(), status: "completed", role: "assistant", text: "The impeller transfers rotational energy from the motor to pressurize water." },
      ],
    };

    const okRes = await ingestPost(
      new Request("http://localhost/api/conversations/ingest", {
        method: "POST",
        headers: { "content-type": "application/json", "x-arture-ingest-key": "test-ingest-secret" },
        body: JSON.stringify(ingestPayload),
      })
    );
    assert.equal(okRes.status, 200);
    const okBody = await okRes.json();
    assert.equal(okBody.acceptedEvents, 3);
    assert.equal(okBody.worker?.id, workerRes.insertedId.toHexString());

    // Replay same batch -> idempotent event count remains 3
    await ingestPost(
      new Request("http://localhost/api/conversations/ingest", {
        method: "POST",
        headers: { "content-type": "application/json", "x-arture-ingest-key": "test-ingest-secret" },
        body: JSON.stringify(ingestPayload),
      })
    );

    const byWorker = await listConversations(db, { workerId: workerRes.insertedId.toHexString(), taskType: "Education" });
    assert.equal(byWorker.sessions.length, 1);
    assert.equal(byWorker.sessions[0].taskType, "Education");
    assert.equal(byWorker.sessions[0].source, "direct");

    const full = await getConversation(db, convId);
    assert.equal(full?.events.length, 3);
    assert.equal((full?.events[1].arguments as Record<string, unknown>)?.apiKey, undefined);

    void hashPassword;
    await client.close();
  } finally {
    await closeArtureDb();
    await mongo.stop();
  }
});
```

---

### PHASE 4: Unity `com.convai.openai` Multi-Tenant Config, RAG Filtering & Providers

> **Parity reminder**: After finishing Phases 4 & 5 inside `Arture-AR-6000.4.0f1/Packages/com.convai.openai/`, copy all updated and newly added files inside `Packages/com.convai.openai/` into `ConversationalAIOpenSource/com.convai.openai/`.

#### Step 4.1 — Update `d:\ThisPC\Documents\ArtureUnity\Arture-AR-6000.4.0f1\Packages\com.convai.openai\Runtime\Scripts\OpenAIConfig.cs`
Replace lines 18–47:

Target:
```csharp
        [Tooltip("Asset identifier sent to the relay (e.g. ATR-DEMO-PUMP-001).")]
        public string assetCode = "ATR-DEMO-PUMP-001";

        [Tooltip("Technician phone number sent in arture.identify for worker identification.")]
        public string workerPhone;

        [Header("Direct OpenAI Realtime & Fallback")]
        [Tooltip("Direct OpenAI realtime endpoint (used when preferDirectOpenAI is true or relay fails).")]
        public string directOpenAIWebsocketUrl = "wss://api.openai.com/v1/realtime";

        [Tooltip("Primary OpenAI API key (sk-...) used for direct realtime voice connection and fallback.")]
        public string fallbackOpenAIApiKey;

        [Tooltip("When true and an OpenAI API key is available, audio connects straight to OpenAI Realtime and skips the Arture relay (lowest latency). Turn off to route through the relay.")]
        public bool preferDirectOpenAI = true;

        /// <summary>
        /// Canonical property accessor for the OpenAI API key.
        /// </summary>
        public string apiKey
        {
            get => fallbackOpenAIApiKey;
            set => fallbackOpenAIApiKey = value;
        }

        [Header("Vector Database (RAG)")]
        [Tooltip("Optional Vector DB / Knowledge Base configuration for semantic RAG retrieval.")]
        public OpenAI.RAG.RagConfig vectorDbConfig;
    }
}
```

Replacement:
```csharp
        [Tooltip("Asset identifier sent to the relay and website logs (e.g. ATR-DEMO-PUMP-001).")]
        public string assetCode = "ATR-DEMO-PUMP-001";

        [Header("Worker, Factory & Corporation Identity")]
        [Tooltip("Corporation code scoping VectorDB pulls and session logs.")]
        public string corporationCode = "CORP-ARTURE-MFG";

        [Tooltip("Display name of the active corporation.")]
        public string corporationName = "Arture Precision Manufacturing";

        [Tooltip("Factory code scoping VectorDB pulls and session logs.")]
        public string factoryCode = "FAC-PUNE-01";

        [Tooltip("Display name of the active factory.")]
        public string factoryName = "Pune Pump Plant 01";

        [Tooltip("Active worker display name (real operator profile until login UI is added).")]
        public string workerName = "Asha Mehta";

        [Tooltip("Active worker phone number sent in arture.identify and serverless transcript logs.")]
        public string workerPhone = "+91 90000 00001";

        [Tooltip("Current work session task category (Education, Maintenance, Operation, Inspection, Troubleshooting).")]
        public string defaultTaskType = "Maintenance";

        [Header("Serverless Website Transcript Sync (MongoDB via Next.js API)")]
        [Tooltip("Base URL of arture-appsite (e.g. https://your-site.vercel.app). Leave empty to disable HTTP transcript upload.")]
        public string websiteApiBaseUrl = "";

        [Tooltip("Shared secret matching ARTURE_INGEST_KEY on arture-appsite (x-arture-ingest-key header).")]
        public string websiteIngestKey = "";

        [Tooltip("Seconds between periodic transcript flushes to arture-appsite /api/conversations/ingest.")]
        [Range(15f, 600f)]
        public float transcriptSyncIntervalSeconds = 120f;

        [Header("Direct OpenAI Realtime & Fallback")]
        [Tooltip("Direct OpenAI realtime endpoint (used when preferDirectOpenAI is true or relay fails).")]
        public string directOpenAIWebsocketUrl = "wss://api.openai.com/v1/realtime";

        [Tooltip("Primary OpenAI API key (sk-...) used for direct realtime voice connection and fallback.")]
        public string fallbackOpenAIApiKey;

        [Tooltip("When true and an OpenAI API key is available, audio connects straight to OpenAI Realtime and skips the Arture relay (lowest latency). Turn off to route through the relay.")]
        public bool preferDirectOpenAI = true;

        /// <summary>
        /// Canonical property accessor for the OpenAI API key.
        /// </summary>
        public string apiKey
        {
            get => fallbackOpenAIApiKey;
            set => fallbackOpenAIApiKey = value;
        }

        [Header("Vector Database (RAG)")]
        [Tooltip("Optional Vector DB / Knowledge Base configuration for semantic RAG retrieval.")]
        public OpenAI.RAG.RagConfig vectorDbConfig;
    }
}
```

---

#### Step 4.2 — Update `d:\ThisPC\Documents\ArtureUnity\Arture-AR-6000.4.0f1\Packages\com.convai.openai\Runtime\RAG\Models\RagModels.cs`
Replace lines 51–131 to add `RagTenantFilter`, `RagDocumentManifestEntry`, `corporationCode` / `factoryCode` / `tags` / `documentSummary` on `DocumentChunk`, and JSON metadata helper methods:

Target:
```csharp
    /// <summary>
    /// Represents an individual ingested chunk of text with its corresponding embedding vector and metadata.
    /// </summary>
    [Serializable]
    public class DocumentChunk
    {
        [Tooltip("Unique identifier for this chunk (e.g. documentId_chunkIndex).")]
        public string id;

        [Tooltip("Identifier for the parent document.")]
        public string documentId;

        [Tooltip("Original file name or URI source of this chunk.")]
        public string sourceName;

        [Tooltip("Zero-based index of this chunk within the source document.")]
        public int chunkIndex;

        [TextArea(3, 8)]
        [Tooltip("Extracted text content of the chunk.")]
        public string text;

        [Tooltip("Normalized embedding vector for this chunk.")]
        public float[] embedding;

        [TextArea(1, 3)]
        [Tooltip("Optional serialized JSON metadata (page numbers, section headers, timestamps).")]
        public string metadataJson;

        public DocumentChunk()
        {
        }

        public DocumentChunk(string id, string documentId, string sourceName, int chunkIndex, string text, float[] embedding = null, string metadataJson = null)
        {
            this.id = id;
            this.documentId = documentId;
            this.sourceName = sourceName;
            this.chunkIndex = chunkIndex;
            this.text = text;
            this.embedding = embedding;
            this.metadataJson = metadataJson ?? string.Empty;
        }

        public override string ToString()
        {
            var preview = !string.IsNullOrEmpty(text) 
                ? text.Substring(0, Math.Min(60, text.Length)).Replace("\n", " ") 
                : string.Empty;
            return $"[{sourceName} #{chunkIndex}] {preview}...";
        }
    }

    /// <summary>
    /// Represents a similarity search match returned from a vector database query.
    /// </summary>
    [Serializable]
    public class RagSearchResult
    {
        [Tooltip("The matched document chunk.")]
        public DocumentChunk chunk;

        [Tooltip("Similarity score (typically cosine similarity between 0.0 and 1.0).")]
        public float score;

        public RagSearchResult()
        {
        }

        public RagSearchResult(DocumentChunk chunk, float score)
        {
            this.chunk = chunk;
            this.score = score;
        }

        public override string ToString()
        {
            return $"[Score: {score:F3}] {chunk?.sourceName} (#{chunk?.chunkIndex})";
        }
    }
}
```

Replacement:
```csharp
    /// <summary>
    /// Tenant scope filter used when syncing or querying vectors for a specific corporation and factory.
    /// Empty fields act as wildcards.
    /// </summary>
    [Serializable]
    public sealed class RagTenantFilter
    {
        public string corporationCode = string.Empty;
        public string factoryCode = string.Empty;

        public bool IsEmpty => string.IsNullOrWhiteSpace(corporationCode) && string.IsNullOrWhiteSpace(factoryCode);

        public RagTenantFilter() { }

        public RagTenantFilter(string corporationCode, string factoryCode)
        {
            this.corporationCode = corporationCode?.Trim().ToUpperInvariant() ?? string.Empty;
            this.factoryCode = factoryCode?.Trim().ToUpperInvariant() ?? string.Empty;
        }

        public bool Matches(DocumentChunk chunk)
        {
            if (chunk == null) return false;
            return Matches(chunk.corporationCode, chunk.factoryCode);
        }

        public bool Matches(string chunkCorp, string chunkFactory)
        {
            if (!string.IsNullOrWhiteSpace(corporationCode))
            {
                if (!string.Equals(chunkCorp?.Trim(), corporationCode.Trim(), StringComparison.OrdinalIgnoreCase))
                    return false;
            }
            if (!string.IsNullOrWhiteSpace(factoryCode))
            {
                if (!string.Equals(chunkFactory?.Trim(), factoryCode.Trim(), StringComparison.OrdinalIgnoreCase))
                    return false;
            }
            return true;
        }

        public string FingerprintKey => $"{corporationCode?.Trim().ToUpperInvariant() ?? "*"}|{factoryCode?.Trim().ToUpperInvariant() ?? "*"}";
    }

    /// <summary>
    /// Compact document summary entry extracted from synced chunks so the voice model knows what manuals exist.
    /// </summary>
    [Serializable]
    public sealed class RagDocumentManifestEntry
    {
        public string sourceName;
        public string corporationCode;
        public string factoryCode;
        public string tags;
        public string summary;
        public int chunkCount;
    }

    /// <summary>
    /// Represents an individual ingested chunk of text with its corresponding embedding vector and metadata.
    /// </summary>
    [Serializable]
    public class DocumentChunk
    {
        [Tooltip("Unique identifier for this chunk (e.g. documentId_chunkIndex).")]
        public string id;

        [Tooltip("Identifier for the parent document.")]
        public string documentId;

        [Tooltip("Original file name or URI source of this chunk.")]
        public string sourceName;

        [Tooltip("Zero-based index of this chunk within the source document.")]
        public int chunkIndex;

        [TextArea(3, 8)]
        [Tooltip("Extracted text content of the chunk.")]
        public string text;

        [Tooltip("Normalized embedding vector for this chunk.")]
        public float[] embedding;

        [Tooltip("Owning corporation code for multi-tenant filtering.")]
        public string corporationCode;

        [Tooltip("Owning factory code for multi-tenant filtering.")]
        public string factoryCode;

        [Tooltip("Comma-separated semantic tags for this manual (e.g. pump, maintenance, torque).")]
        public string tags;

        [Tooltip("Short summary describing what data this manual contains.")]
        public string documentSummary;

        [TextArea(1, 3)]
        [Tooltip("Optional serialized JSON metadata (page numbers, section headers, tenant codes, tags, timestamps).")]
        public string metadataJson;

        public DocumentChunk()
        {
        }

        public DocumentChunk(
            string id,
            string documentId,
            string sourceName,
            int chunkIndex,
            string text,
            float[] embedding = null,
            string metadataJson = null,
            string corporationCode = null,
            string factoryCode = null,
            string tags = null,
            string documentSummary = null)
        {
            this.id = id;
            this.documentId = documentId;
            this.sourceName = sourceName;
            this.chunkIndex = chunkIndex;
            this.text = text;
            this.embedding = embedding;
            this.corporationCode = corporationCode ?? string.Empty;
            this.factoryCode = factoryCode ?? string.Empty;
            this.tags = tags ?? string.Empty;
            this.documentSummary = documentSummary ?? string.Empty;
            this.metadataJson = metadataJson ?? string.Empty;
            HydrateTenantFromMetadataJson();
        }

        public void HydrateTenantFromMetadataJson()
        {
            if (string.IsNullOrWhiteSpace(metadataJson)) return;
            try
            {
                var obj = Newtonsoft.Json.Linq.JObject.Parse(metadataJson);
                if (string.IsNullOrWhiteSpace(corporationCode))
                    corporationCode = obj["corporation_code"]?.ToString() ?? obj["corporationCode"]?.ToString() ?? string.Empty;
                if (string.IsNullOrWhiteSpace(factoryCode))
                    factoryCode = obj["factory_code"]?.ToString() ?? obj["factoryCode"]?.ToString() ?? string.Empty;
                if (string.IsNullOrWhiteSpace(tags))
                    tags = obj["tags"]?.ToString() ?? string.Empty;
                if (string.IsNullOrWhiteSpace(documentSummary))
                    documentSummary = obj["document_summary"]?.ToString() ?? obj["documentSummary"]?.ToString() ?? string.Empty;
            }
            catch
            {
                // Ignore malformed optional metadataJson
            }
        }

        public string BuildMergedMetadataJson()
        {
            Newtonsoft.Json.Linq.JObject obj;
            try
            {
                obj = !string.IsNullOrWhiteSpace(metadataJson)
                    ? Newtonsoft.Json.Linq.JObject.Parse(metadataJson)
                    : new Newtonsoft.Json.Linq.JObject();
            }
            catch
            {
                obj = new Newtonsoft.Json.Linq.JObject { ["raw"] = metadataJson };
            }

            if (!string.IsNullOrWhiteSpace(corporationCode)) obj["corporation_code"] = corporationCode.Trim().ToUpperInvariant();
            if (!string.IsNullOrWhiteSpace(factoryCode)) obj["factory_code"] = factoryCode.Trim().ToUpperInvariant();
            if (!string.IsNullOrWhiteSpace(tags)) obj["tags"] = tags.Trim();
            if (!string.IsNullOrWhiteSpace(documentSummary)) obj["document_summary"] = documentSummary.Trim();
            return obj.ToString(Newtonsoft.Json.Formatting.None);
        }

        public override string ToString()
        {
            var preview = !string.IsNullOrEmpty(text)
                ? text.Substring(0, Math.Min(60, text.Length)).Replace("\n", " ")
                : string.Empty;
            return $"[{sourceName} #{chunkIndex}] {preview}...";
        }
    }

    /// <summary>
    /// Represents a similarity search match returned from a vector database query.
    /// </summary>
    [Serializable]
    public class RagSearchResult
    {
        [Tooltip("The matched document chunk.")]
        public DocumentChunk chunk;

        [Tooltip("Similarity score (typically cosine similarity between 0.0 and 1.0).")]
        public float score;

        public RagSearchResult()
        {
        }

        public RagSearchResult(DocumentChunk chunk, float score)
        {
            this.chunk = chunk;
            this.score = score;
        }

        public override string ToString()
        {
            return $"[Score: {score:F3}] {chunk?.sourceName} (#{chunk?.chunkIndex})";
        }
    }
}
```

---

#### Step 4.3 — Update `d:\ThisPC\Documents\ArtureUnity\Arture-AR-6000.4.0f1\Packages\com.convai.openai\Runtime\RAG\Models\RagConfig.cs`
Add tenant scoping fields and helpers inheriting from `OpenAIConfig` when overrides are blank (lines 176–185 and lines 225–248):

Target 1 (lines 176–185):
```csharp
        [Header("Realtime Tool Definition")]
        [Tooltip("Function name registered in AgentToolRegistry for autonomous tool calling.")]
        public string toolName = "search_knowledge_base";
```
Replacement 1:
```csharp
        [Header("Multi-Tenant Scope (Corporation / Factory)")]
        [Tooltip("When enabled, startup cache sync and remote queries filter chunks to the active worker's corporation and factory.")]
        public bool filterByTenant = true;

        [Tooltip("Optional override; leave blank to inherit corporationCode from linked OpenAIConfig.")]
        public string corporationCodeOverride = "";

        [Tooltip("Optional override; leave blank to inherit factoryCode from linked OpenAIConfig.")]
        public string factoryCodeOverride = "";

        [Header("Realtime Tool Definition")]
        [Tooltip("Function name registered in AgentToolRegistry for autonomous tool calling.")]
        public string toolName = "search_knowledge_base";
```

Target 2 (lines 225–248):
```csharp
        /// <summary>
        /// Returns the effective API key for vector store queries (prefers runtimeApiKey, falls back to override).
        /// </summary>
        public string GetEffectiveBackendApiKey(string overrideKey = null)
        {
            if (!string.IsNullOrEmpty(overrideKey)) return overrideKey;

            switch (backendType)
            {
                case VectorBackendType.Qdrant:
                    if (!string.IsNullOrWhiteSpace(qdrantApiKey)) return qdrantApiKey;
                    break;
                case VectorBackendType.Pinecone:
                    if (!string.IsNullOrWhiteSpace(pineconeApiKey)) return pineconeApiKey;
                    break;
                case VectorBackendType.SupabasePgVector:
                    if (!string.IsNullOrWhiteSpace(supabaseApiKey)) return supabaseApiKey;
                    break;
            }

            return runtimeApiKey;
        }
    }
}
```
Replacement 2:
```csharp
        public OpenAIConfig ResolveOpenAIConfig()
        {
            return openAIConfig != null ? openAIConfig : Resources.Load<OpenAIConfig>("OpenAIConfig");
        }

        public string GetEffectiveCorporationCode()
        {
            if (!string.IsNullOrWhiteSpace(corporationCodeOverride))
                return corporationCodeOverride.Trim().ToUpperInvariant();
            var cfg = ResolveOpenAIConfig();
            return cfg != null && !string.IsNullOrWhiteSpace(cfg.corporationCode)
                ? cfg.corporationCode.Trim().ToUpperInvariant()
                : string.Empty;
        }

        public string GetEffectiveFactoryCode()
        {
            if (!string.IsNullOrWhiteSpace(factoryCodeOverride))
                return factoryCodeOverride.Trim().ToUpperInvariant();
            var cfg = ResolveOpenAIConfig();
            return cfg != null && !string.IsNullOrWhiteSpace(cfg.factoryCode)
                ? cfg.factoryCode.Trim().ToUpperInvariant()
                : string.Empty;
        }

        public RagTenantFilter GetEffectiveTenantFilter()
        {
            if (!filterByTenant) return null;
            var corp = GetEffectiveCorporationCode();
            var fac = GetEffectiveFactoryCode();
            if (string.IsNullOrWhiteSpace(corp) && string.IsNullOrWhiteSpace(fac)) return null;
            return new RagTenantFilter(corp, fac);
        }

        /// <summary>
        /// Returns the effective API key for vector store queries (prefers runtimeApiKey, falls back to override).
        /// </summary>
        public string GetEffectiveBackendApiKey(string overrideKey = null)
        {
            if (!string.IsNullOrEmpty(overrideKey)) return overrideKey;

            switch (backendType)
            {
                case VectorBackendType.Qdrant:
                    if (!string.IsNullOrWhiteSpace(qdrantApiKey)) return qdrantApiKey;
                    break;
                case VectorBackendType.Pinecone:
                    if (!string.IsNullOrWhiteSpace(pineconeApiKey)) return pineconeApiKey;
                    break;
                case VectorBackendType.SupabasePgVector:
                    if (!string.IsNullOrWhiteSpace(supabaseApiKey)) return supabaseApiKey;
                    break;
            }

            return runtimeApiKey;
        }
    }
}
```

---

#### Step 4.4 — Update `IVectorStoreProvider.cs` & `IBulkExportProvider.cs`

In `d:\ThisPC\Documents\ArtureUnity\Arture-AR-6000.4.0f1\Packages\com.convai.openai\Runtime\RAG\Core\IVectorStoreProvider.cs` (lines 25–35):
Target:
```csharp
        Task<(List<RagSearchResult> results, string error)> QueryAsync(float[] queryEmbedding, int topK, float minScore, string apiKeyOverride = null);
```
Replacement:
```csharp
        Task<(List<RagSearchResult> results, string error)> QueryAsync(float[] queryEmbedding, int topK, float minScore, string apiKeyOverride = null, RagTenantFilter filter = null);
```

In `d:\ThisPC\Documents\ArtureUnity\Arture-AR-6000.4.0f1\Packages\com.convai.openai\Runtime\RAG\Interfaces\IBulkExportProvider.cs` (lines 12–19):
Target:
```csharp
        Task<(List<DocumentChunk> chunks, string error)> ExportAllAsync(string apiKeyOverride = null);
    }
}
```
Replacement:
```csharp
        Task<(List<DocumentChunk> chunks, string error)> ExportAllAsync(string apiKeyOverride = null, RagTenantFilter filter = null);
    }
}
```

---

#### Step 4.5 — Update All 4 Vector Providers for Metadata Persistence & Tenant Filtering

1. `Packages/com.convai.openai/Runtime/RAG/Providers/LocalAssetVectorProvider.cs` (lines 68–107 and lines 173–211):

Target 1 (lines 68–107):
```csharp
        public Task<(List<RagSearchResult> results, string error)> QueryAsync(
            float[] queryEmbedding,
            int topK,
            float minScore,
            string apiKeyOverride = null)
        {
            var results = new List<RagSearchResult>();

            if (_config == null || _config.localDatabase == null)
            {
                return Task.FromResult((results, (string)null));
            }

            var chunks = _config.localDatabase.chunks;
            if (chunks == null || chunks.Count == 0 || queryEmbedding == null || queryEmbedding.Length == 0)
            {
                return Task.FromResult((results, (string)null));
            }

            int targetTopK = topK > 0 ? topK : (_config.topK > 0 ? _config.topK : 3);

            for (int i = 0; i < chunks.Count; i++)
            {
                var chunk = chunks[i];
                if (chunk == null || chunk.embedding == null || chunk.embedding.Length == 0)
                {
                    continue;
                }

                float score = VectorMath.CosineSimilarity(queryEmbedding, chunk.embedding);
```
Replacement 1:
```csharp
        public Task<(List<RagSearchResult> results, string error)> QueryAsync(
            float[] queryEmbedding,
            int topK,
            float minScore,
            string apiKeyOverride = null,
            RagTenantFilter filter = null)
        {
            var results = new List<RagSearchResult>();

            if (_config == null || _config.localDatabase == null)
            {
                return Task.FromResult((results, (string)null));
            }

            var chunks = _config.localDatabase.chunks;
            if (chunks == null || chunks.Count == 0 || queryEmbedding == null || queryEmbedding.Length == 0)
            {
                return Task.FromResult((results, (string)null));
            }

            int targetTopK = topK > 0 ? topK : (_config.topK > 0 ? _config.topK : 3);

            for (int i = 0; i < chunks.Count; i++)
            {
                var chunk = chunks[i];
                if (chunk == null || chunk.embedding == null || chunk.embedding.Length == 0)
                {
                    continue;
                }
                chunk.HydrateTenantFromMetadataJson();
                if (filter != null && !filter.IsEmpty && !filter.Matches(chunk))
                {
                    continue;
                }

                float score = VectorMath.CosineSimilarity(queryEmbedding, chunk.embedding);
```

Target 2 (lines 173–211):
```csharp
        public Task<(List<DocumentChunk> chunks, string error)> ExportAllAsync(string apiKeyOverride = null)
        {
            var exported = new List<DocumentChunk>();
            if (_config == null || _config.localDatabase == null)
            {
                return Task.FromResult((exported, "Local database ScriptableObject is not assigned in RagConfig."));
            }

            var source = _config.localDatabase.chunks;
            if (source == null || source.Count == 0)
            {
                return Task.FromResult((exported, (string)null));
            }

            for (int i = 0; i < source.Count; i++)
            {
                var c = source[i];
                if (c == null || string.IsNullOrWhiteSpace(c.text)) continue;

                float[] vecCopy = null;
                if (c.embedding != null && c.embedding.Length > 0)
                {
                    vecCopy = (float[])c.embedding.Clone();
                }

                exported.Add(new DocumentChunk(
                    c.id,
                    c.documentId,
                    c.sourceName,
                    c.chunkIndex,
                    c.text,
                    vecCopy,
                    c.metadataJson
                ));
            }

            return Task.FromResult((exported, (string)null));
        }
```
Replacement 2:
```csharp
        public Task<(List<DocumentChunk> chunks, string error)> ExportAllAsync(string apiKeyOverride = null, RagTenantFilter filter = null)
        {
            var exported = new List<DocumentChunk>();
            if (_config == null || _config.localDatabase == null)
            {
                return Task.FromResult((exported, "Local database ScriptableObject is not assigned in RagConfig."));
            }

            var source = _config.localDatabase.chunks;
            if (source == null || source.Count == 0)
            {
                return Task.FromResult((exported, (string)null));
            }

            for (int i = 0; i < source.Count; i++)
            {
                var c = source[i];
                if (c == null || string.IsNullOrWhiteSpace(c.text)) continue;
                c.HydrateTenantFromMetadataJson();
                if (filter != null && !filter.IsEmpty && !filter.Matches(c)) continue;

                float[] vecCopy = null;
                if (c.embedding != null && c.embedding.Length > 0)
                {
                    vecCopy = (float[])c.embedding.Clone();
                }

                exported.Add(new DocumentChunk(
                    c.id,
                    c.documentId,
                    c.sourceName,
                    c.chunkIndex,
                    c.text,
                    vecCopy,
                    c.BuildMergedMetadataJson(),
                    c.corporationCode,
                    c.factoryCode,
                    c.tags,
                    c.documentSummary
                ));
            }

            return Task.FromResult((exported, (string)null));
        }
```

2. `Packages/com.convai.openai/Runtime/RAG/Providers/QdrantVectorProvider.cs`:

Target 1 (lines 98–107):
```csharp
                    var payload = new JObject
                    {
                        ["chunk_id"] = chunk.id ?? string.Empty,
                        ["document_id"] = chunk.documentId ?? string.Empty,
                        ["source_name"] = chunk.sourceName ?? string.Empty,
                        ["chunk_index"] = chunk.chunkIndex,
                        ["text"] = chunk.text ?? string.Empty,
                        ["metadata_json"] = chunk.metadataJson ?? string.Empty
                    };
```
Replacement 1:
```csharp
                    chunk.HydrateTenantFromMetadataJson();
                    var payload = new JObject
                    {
                        ["chunk_id"] = chunk.id ?? string.Empty,
                        ["document_id"] = chunk.documentId ?? string.Empty,
                        ["source_name"] = chunk.sourceName ?? string.Empty,
                        ["chunk_index"] = chunk.chunkIndex,
                        ["text"] = chunk.text ?? string.Empty,
                        ["corporation_code"] = chunk.corporationCode ?? string.Empty,
                        ["factory_code"] = chunk.factoryCode ?? string.Empty,
                        ["tags"] = chunk.tags ?? string.Empty,
                        ["document_summary"] = chunk.documentSummary ?? string.Empty,
                        ["metadata_json"] = chunk.BuildMergedMetadataJson()
                    };
```

Target 2 (lines 165–207):
```csharp
        public async Task<(List<RagSearchResult> results, string error)> QueryAsync(
            float[] queryEmbedding,
            int topK,
            float minScore,
            string apiKeyOverride = null)
        {
            var results = new List<RagSearchResult>();

            if (_config == null)
            {
                return (results, "RagConfig is null.");
            }

            if (queryEmbedding == null || queryEmbedding.Length == 0)
            {
                return (results, "Query embedding vector is empty or null.");
            }

            string baseUri = GetBaseUri();
            if (string.IsNullOrEmpty(baseUri))
            {
                return (results, "Qdrant Database URI is not configured in RagConfig.");
            }

            string collection = GetCollectionName();
            string apiKey = GetApiKey(apiKeyOverride);
            string url = $"{baseUri}/collections/{collection}/points/search";

            int limit = topK > 0 ? topK : 3;

            var requestBody = new JObject
            {
                ["vector"] = new JArray(queryEmbedding),
                ["limit"] = limit,
                ["with_payload"] = true
            };

            if (minScore > 0f)
            {
                requestBody["score_threshold"] = minScore;
            }
```
Replacement 2:
```csharp
        public async Task<(List<RagSearchResult> results, string error)> QueryAsync(
            float[] queryEmbedding,
            int topK,
            float minScore,
            string apiKeyOverride = null,
            RagTenantFilter filter = null)
        {
            var results = new List<RagSearchResult>();

            if (_config == null)
            {
                return (results, "RagConfig is null.");
            }

            if (queryEmbedding == null || queryEmbedding.Length == 0)
            {
                return (results, "Query embedding vector is empty or null.");
            }

            string baseUri = GetBaseUri();
            if (string.IsNullOrEmpty(baseUri))
            {
                return (results, "Qdrant Database URI is not configured in RagConfig.");
            }

            string collection = GetCollectionName();
            string apiKey = GetApiKey(apiKeyOverride);
            string url = $"{baseUri}/collections/{collection}/points/search";

            int limit = topK > 0 ? topK : 3;
            int requestLimit = (filter != null && !filter.IsEmpty) ? Math.Max(limit * 4, limit) : limit;

            var requestBody = new JObject
            {
                ["vector"] = new JArray(queryEmbedding),
                ["limit"] = requestLimit,
                ["with_payload"] = true
            };

            if (minScore > 0f)
            {
                requestBody["score_threshold"] = minScore;
            }
```

Target 3 (lines 241–263 of `QdrantVectorProvider.cs`):
```csharp
                        foreach (var match in matches)
                        {
                            float score = (float)(match["score"] ?? 0.0);
                            if (minScore > 0f && score < minScore)
                            {
                                continue;
                            }

                            var payload = match["payload"] as JObject;
                            string chunkId = payload?["chunk_id"]?.ToString() ?? match["id"]?.ToString();
                            string docId = payload?["document_id"]?.ToString() ?? string.Empty;
                            string sourceName = payload?["source_name"]?.ToString() ?? string.Empty;
                            int chunkIndex = payload?["chunk_index"]?.Value<int>() ?? 0;
                            string text = payload?["text"]?.ToString() ?? payload?["content"]?.ToString() ?? string.Empty;
                            string metadata = payload?["metadata_json"]?.ToString() ?? string.Empty;

                            var chunk = new DocumentChunk(chunkId, docId, sourceName, chunkIndex, text, null, metadata);
                            results.Add(new RagSearchResult(chunk, score));
                        }
                    }

                    results.Sort((a, b) => b.score.CompareTo(a.score));
```
Replacement 3:
```csharp
                        foreach (var match in matches)
                        {
                            float score = (float)(match["score"] ?? 0.0);
                            if (minScore > 0f && score < minScore)
                            {
                                continue;
                            }

                            var payload = match["payload"] as JObject;
                            string chunkId = payload?["chunk_id"]?.ToString() ?? match["id"]?.ToString();
                            string docId = payload?["document_id"]?.ToString() ?? string.Empty;
                            string sourceName = payload?["source_name"]?.ToString() ?? string.Empty;
                            int chunkIndex = payload?["chunk_index"]?.Value<int>() ?? 0;
                            string text = payload?["text"]?.ToString() ?? payload?["content"]?.ToString() ?? string.Empty;
                            string metadata = payload?["metadata_json"]?.ToString() ?? string.Empty;
                            string corpCode = payload?["corporation_code"]?.ToString() ?? string.Empty;
                            string facCode = payload?["factory_code"]?.ToString() ?? string.Empty;
                            string tags = payload?["tags"]?.ToString() ?? string.Empty;
                            string docSummary = payload?["document_summary"]?.ToString() ?? string.Empty;

                            var chunk = new DocumentChunk(chunkId, docId, sourceName, chunkIndex, text, null, metadata, corpCode, facCode, tags, docSummary);
                            if (filter != null && !filter.IsEmpty && !filter.Matches(chunk))
                            {
                                continue;
                            }
                            results.Add(new RagSearchResult(chunk, score));
                        }
                    }

                    results.Sort((a, b) => b.score.CompareTo(a.score));
                    if (results.Count > limit)
                    {
                        results.RemoveRange(limit, results.Count - limit);
                    }
```

Target 4 (lines 552–576 of `QdrantVectorProvider.cs` — filter exported chunks client-side in `ExportAllAsync` so Qdrant Cloud never throws 400 on unindexed payload fields):
```csharp
        public async Task<(List<DocumentChunk> chunks, string error)> ExportAllAsync(string apiKeyOverride = null)
        {
            var all = new List<DocumentChunk>();
            string baseUri = GetBaseUri();
            if (string.IsNullOrEmpty(baseUri))
            {
                return (all, "Qdrant Database URI is not configured in RagConfig.");
            }

            string url = $"{baseUri}/collections/{GetCollectionName()}/points/scroll";
            string apiKey = GetApiKey(apiKeyOverride);
            JToken offset = null;

            for (int page = 0; page < 400; page++)
            {
                var requestBody = new JObject
                {
                    ["limit"] = 128,
                    ["with_payload"] = true,
                    ["with_vector"] = true
                };
```
Replacement 4:
```csharp
        public async Task<(List<DocumentChunk> chunks, string error)> ExportAllAsync(string apiKeyOverride = null, RagTenantFilter filter = null)
        {
            var all = new List<DocumentChunk>();
            string baseUri = GetBaseUri();
            if (string.IsNullOrEmpty(baseUri))
            {
                return (all, "Qdrant Database URI is not configured in RagConfig.");
            }

            string url = $"{baseUri}/collections/{GetCollectionName()}/points/scroll";
            string apiKey = GetApiKey(apiKeyOverride);
            JToken offset = null;

            for (int page = 0; page < 400; page++)
            {
                var requestBody = new JObject
                {
                    ["limit"] = 128,
                    ["with_payload"] = true,
                    ["with_vector"] = true
                };
```

Target 5 (lines 605–607 of `QdrantVectorProvider.cs`):
```csharp
                    var (pageChunks, next) = await Task.Run(() => ParseScrollPage(responseText));
                    all.AddRange(pageChunks);
                    offset = next;
```
Replacement 5:
```csharp
                    var (pageChunks, next) = await Task.Run(() => ParseScrollPage(responseText));
                    if (filter != null && !filter.IsEmpty)
                    {
                        pageChunks.RemoveAll(c => !filter.Matches(c));
                    }
                    all.AddRange(pageChunks);
                    offset = next;
```

Target 6 (lines 640–661 of `QdrantVectorProvider.cs` inside `ParseScrollPage`):
```csharp
                    string chunkId = payload?["chunk_id"]?.ToString() ?? point["id"]?.ToString();
                    string docId = payload?["document_id"]?.ToString() ?? string.Empty;
                    string sourceName = payload?["source_name"]?.ToString() ?? string.Empty;
                    int chunkIndex = payload?["chunk_index"]?.Value<int>() ?? 0;
                    string metadata = payload?["metadata_json"]?.ToString() ?? string.Empty;

                    float[] vector = null;
                    var vec = point["vector"] as JArray;
                    if (vec != null && vec.Count > 0)
                    {
                        vector = new float[vec.Count];
                        for (int i = 0; i < vec.Count; i++)
                        {
                            vector[i] = (float)vec[i];
                        }
                    }

                    chunks.Add(new DocumentChunk(chunkId, docId, sourceName, chunkIndex, text, vector, metadata));
```
Replacement 6:
```csharp
                    string chunkId = payload?["chunk_id"]?.ToString() ?? point["id"]?.ToString();
                    string docId = payload?["document_id"]?.ToString() ?? string.Empty;
                    string sourceName = payload?["source_name"]?.ToString() ?? string.Empty;
                    int chunkIndex = payload?["chunk_index"]?.Value<int>() ?? 0;
                    string metadata = payload?["metadata_json"]?.ToString() ?? string.Empty;
                    string corpCode = payload?["corporation_code"]?.ToString() ?? string.Empty;
                    string facCode = payload?["factory_code"]?.ToString() ?? string.Empty;
                    string tags = payload?["tags"]?.ToString() ?? string.Empty;
                    string docSummary = payload?["document_summary"]?.ToString() ?? string.Empty;

                    float[] vector = null;
                    var vec = point["vector"] as JArray;
                    if (vec != null && vec.Count > 0)
                    {
                        vector = new float[vec.Count];
                        for (int i = 0; i < vec.Count; i++)
                        {
                            vector[i] = (float)vec[i];
                        }
                    }

                    chunks.Add(new DocumentChunk(chunkId, docId, sourceName, chunkIndex, text, vector, metadata, corpCode, facCode, tags, docSummary));
```

3. `Packages/com.convai.openai/Runtime/RAG/Providers/PineconeVectorProvider.cs`:

Fix BOTH the missing `metadataJson` bug AND add tenant metadata fields + `filter`:
Target 1 (lines 82–90):
```csharp
                var metadata = new JObject
                {
                    ["document_id"] = chunk.documentId ?? string.Empty,
                    ["source_name"] = chunk.sourceName ?? string.Empty,
                    ["chunk_index"] = chunk.chunkIndex,
                    ["text"] = chunk.text ?? string.Empty
                };
```
Replacement 1:
```csharp
                chunk.HydrateTenantFromMetadataJson();
                var metadata = new JObject
                {
                    ["document_id"] = chunk.documentId ?? string.Empty,
                    ["source_name"] = chunk.sourceName ?? string.Empty,
                    ["chunk_index"] = chunk.chunkIndex,
                    ["text"] = chunk.text ?? string.Empty,
                    ["corporation_code"] = chunk.corporationCode ?? string.Empty,
                    ["factory_code"] = chunk.factoryCode ?? string.Empty,
                    ["tags"] = chunk.tags ?? string.Empty,
                    ["document_summary"] = chunk.documentSummary ?? string.Empty,
                    ["metadata_json"] = chunk.BuildMergedMetadataJson()
                };
```

Target 2 (lines 158–196):
```csharp
        public async Task<(List<RagSearchResult> results, string error)> QueryAsync(float[] queryEmbedding, int topK, float minScore, string apiKeyOverride = null)
        {
            if (queryEmbedding == null || queryEmbedding.Length == 0)
            {
                return (null, "Query embedding cannot be null or empty.");
            }

            string apiKey = ResolveApiKey(apiKeyOverride);
            if (string.IsNullOrWhiteSpace(apiKey))
            {
                return (null, "Pinecone API key is missing. Set runtimeApiKey in RagConfig or provide apiKeyOverride.");
            }

            string baseUri = ResolveBaseUri(out string uriError);
            if (!string.IsNullOrEmpty(uriError))
            {
                return (null, uriError);
            }

            int effectiveTopK = topK > 0 ? topK : (_config != null ? _config.topK : 3);
            if (effectiveTopK <= 0) effectiveTopK = 3;

            string ns = _config != null ? _config.GetEffectiveCollectionOrTable() : string.Empty;

            var vectorArray = new JArray();
            for (int i = 0; i < queryEmbedding.Length; i++)
            {
                vectorArray.Add(queryEmbedding[i]);
            }

            var requestBody = new JObject
            {
                ["namespace"] = ns ?? string.Empty,
                ["vector"] = vectorArray,
                ["topK"] = effectiveTopK,
                ["includeMetadata"] = true,
                ["includeValues"] = false
            };
```
Replacement 2:
```csharp
        public async Task<(List<RagSearchResult> results, string error)> QueryAsync(float[] queryEmbedding, int topK, float minScore, string apiKeyOverride = null, RagTenantFilter filter = null)
        {
            if (queryEmbedding == null || queryEmbedding.Length == 0)
            {
                return (null, "Query embedding cannot be null or empty.");
            }

            string apiKey = ResolveApiKey(apiKeyOverride);
            if (string.IsNullOrWhiteSpace(apiKey))
            {
                return (null, "Pinecone API key is missing. Set runtimeApiKey in RagConfig or provide apiKeyOverride.");
            }

            string baseUri = ResolveBaseUri(out string uriError);
            if (!string.IsNullOrEmpty(uriError))
            {
                return (null, uriError);
            }

            int effectiveTopK = topK > 0 ? topK : (_config != null ? _config.topK : 3);
            if (effectiveTopK <= 0) effectiveTopK = 3;

            string ns = _config != null ? _config.GetEffectiveCollectionOrTable() : string.Empty;

            var vectorArray = new JArray();
            for (int i = 0; i < queryEmbedding.Length; i++)
            {
                vectorArray.Add(queryEmbedding[i]);
            }

            var requestBody = new JObject
            {
                ["namespace"] = ns ?? string.Empty,
                ["vector"] = vectorArray,
                ["topK"] = effectiveTopK,
                ["includeMetadata"] = true,
                ["includeValues"] = false
            };

            if (filter != null && !filter.IsEmpty)
            {
                var filterObj = new JObject();
                if (!string.IsNullOrWhiteSpace(filter.corporationCode))
                    filterObj["corporation_code"] = new JObject { ["$eq"] = filter.corporationCode.Trim().ToUpperInvariant() };
                if (!string.IsNullOrWhiteSpace(filter.factoryCode))
                    filterObj["factory_code"] = new JObject { ["$eq"] = filter.factoryCode.Trim().ToUpperInvariant() };
                if (filterObj.Count > 0) requestBody["filter"] = filterObj;
            }
```

Target 3 (lines 224–227):
```csharp
                    if (!string.IsNullOrEmpty(responseText) && responseText.IndexOf("document schema", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        return await SearchDocumentsAsync(queryEmbedding, effectiveTopK, minScore, baseUri, ns, apiKey);
                    }
```
Replacement 3:
```csharp
                    if (!string.IsNullOrEmpty(responseText) && responseText.IndexOf("document schema", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        var docSearch = await SearchDocumentsAsync(queryEmbedding, effectiveTopK * (filter != null && !filter.IsEmpty ? 4 : 1), minScore, baseUri, ns, apiKey);
                        if (docSearch.results != null && filter != null && !filter.IsEmpty)
                        {
                            docSearch.results.RemoveAll(r => r?.chunk == null || !filter.Matches(r.chunk));
                            if (docSearch.results.Count > effectiveTopK) docSearch.results.RemoveRange(effectiveTopK, docSearch.results.Count - effectiveTopK);
                        }
                        return docSearch;
                    }
```

Target 4 (lines 379–395 + ExportAllDocumentsAsync forwarding at line 426 & 501 & 513 & 624):
Let's edit the 4 small targets verbatim:
Target 4a (lines 379–382):
```csharp
        public async Task<(List<DocumentChunk> chunks, string error)> ExportAllAsync(string apiKeyOverride = null)
        {
            var all = new List<DocumentChunk>();
```
Replacement 4a:
```csharp
        public async Task<(List<DocumentChunk> chunks, string error)> ExportAllAsync(string apiKeyOverride = null, RagTenantFilter filter = null)
        {
            var all = new List<DocumentChunk>();
```

Target 4b (check line ~422 where `ExportAllDocumentsAsync` is called — note `PineconeVectorProvider.cs` calls `ExportAllDocumentsAsync(baseUri, ns, apiKey)`):
Replace:
```csharp
                if (request.result != UnityWebRequest.Result.Success)
                {
                    if (!string.IsNullOrEmpty(json) && json.IndexOf("document schema", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        return await ExportAllDocumentsAsync(baseUri, ns, apiKey);
                    }
                    return (all, FormatHttpError(request, request.responseCode, json));
                }
```
with:
```csharp
                if (request.result != UnityWebRequest.Result.Success)
                {
                    if (!string.IsNullOrEmpty(json) && json.IndexOf("document schema", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        return await ExportAllDocumentsAsync(baseUri, ns, apiKey, filter);
                    }
                    return (all, FormatHttpError(request, request.responseCode, json));
                }
```

Target 4c (lines 501–514):
```csharp
                    var batchChunks = await Task.Run(() => ParseFetchRecords(fetchText));
                    all.AddRange(batchChunks);
                }
                catch (Exception ex)
                {
                    return (all, $"Failed to parse Pinecone fetch response: {ex.Message}");
                }
            }

            return (all, null);
        }

        private async Task<(List<DocumentChunk> chunks, string error)> ExportAllDocumentsAsync(string baseUri, string ns, string apiKey)
```
Replacement 4c:
```csharp
                    var batchChunks = await Task.Run(() => ParseFetchRecords(fetchText));
                    if (filter != null && !filter.IsEmpty) batchChunks.RemoveAll(c => !filter.Matches(c));
                    all.AddRange(batchChunks);
                }
                catch (Exception ex)
                {
                    return (all, $"Failed to parse Pinecone fetch response: {ex.Message}");
                }
            }

            return (all, null);
        }

        private async Task<(List<DocumentChunk> chunks, string error)> ExportAllDocumentsAsync(string baseUri, string ns, string apiKey, RagTenantFilter filter)
```

Target 4d (lines 624–626):
```csharp
                    var batchChunks = await Task.Run(() => ParseFetchRecords(fetchText));
                    all.AddRange(batchChunks);
```
Replacement 4d:
```csharp
                    var batchChunks = await Task.Run(() => ParseFetchRecords(fetchText));
                    if (filter != null && !filter.IsEmpty) batchChunks.RemoveAll(c => !filter.Matches(c));
                    all.AddRange(batchChunks);
```

Target 5 (lines 770–780):
```csharp
                var doc = new JObject
                {
                    ["_id"] = !string.IsNullOrEmpty(chunk.id) ? chunk.id : Guid.NewGuid().ToString("N"),
                    ["text"] = chunk.text ?? string.Empty,
                    ["document_id"] = chunk.documentId ?? string.Empty,
                    ["source_name"] = chunk.sourceName ?? string.Empty,
                    ["chunk_index"] = chunk.chunkIndex,
                    ["embedding"] = embArray
                };
```
Replacement 5:
```csharp
                chunk.HydrateTenantFromMetadataJson();
                var doc = new JObject
                {
                    ["_id"] = !string.IsNullOrEmpty(chunk.id) ? chunk.id : Guid.NewGuid().ToString("N"),
                    ["text"] = chunk.text ?? string.Empty,
                    ["document_id"] = chunk.documentId ?? string.Empty,
                    ["source_name"] = chunk.sourceName ?? string.Empty,
                    ["chunk_index"] = chunk.chunkIndex,
                    ["corporation_code"] = chunk.corporationCode ?? string.Empty,
                    ["factory_code"] = chunk.factoryCode ?? string.Empty,
                    ["tags"] = chunk.tags ?? string.Empty,
                    ["document_summary"] = chunk.documentSummary ?? string.Empty,
                    ["metadata_json"] = chunk.BuildMergedMetadataJson(),
                    ["embedding"] = embArray
                };
```

Target 6 (line 835):
```csharp
                ["fields"] = new JArray("text", "source_name", "document_id", "chunk_index")
```
Replacement 6:
```csharp
                ["fields"] = new JArray("text", "source_name", "document_id", "chunk_index", "corporation_code", "factory_code", "tags", "document_summary", "metadata_json")
```

4. `Packages/com.convai.openai/Runtime/RAG/Providers/SupabaseVectorProvider.cs`:

Target 1 (lines 78–94):
```csharp
                // Metadata JSON handling
                if (!string.IsNullOrWhiteSpace(chunk.metadataJson))
                {
                    try
                    {
                        chunkObj["metadata"] = JToken.Parse(chunk.metadataJson);
                    }
                    catch
                    {
                        chunkObj["metadata"] = new JObject { ["raw"] = chunk.metadataJson };
                    }
                }
                else
                {
                    chunkObj["metadata"] = new JObject();
                }
```
Replacement 1:
```csharp
                chunk.HydrateTenantFromMetadataJson();
                chunkObj["metadata"] = JToken.Parse(chunk.BuildMergedMetadataJson());
```

Target 2 (lines 152–186 & lines 215–217):
Target 2a (lines 152–186):
```csharp
        public async Task<(List<RagSearchResult> results, string error)> QueryAsync(float[] queryEmbedding, int topK, float minScore, string apiKeyOverride = null)
        {
            if (queryEmbedding == null || queryEmbedding.Length == 0)
            {
                return (new List<RagSearchResult>(), "Query embedding is null or empty.");
            }

            string apiKey = ResolveApiKey(apiKeyOverride);
            if (string.IsNullOrWhiteSpace(apiKey))
            {
                return (null, "Supabase API key is missing. Set runtimeApiKey in RagConfig or provide apiKeyOverride.");
            }

            string baseRestUrl = GetBaseRestUrl();
            if (string.IsNullOrWhiteSpace(baseRestUrl))
            {
                return (null, "Supabase database URI is missing. Set databaseUri in RagConfig.");
            }

            string rpcName = GetRpcFunctionName();
            string endpoint = $"{baseRestUrl}/rpc/{rpcName}";

            var queryArray = new JArray();
            for (int i = 0; i < queryEmbedding.Length; i++)
            {
                queryArray.Add(queryEmbedding[i]);
            }

            var requestBody = new JObject
            {
                ["query_embedding"] = queryArray,
                ["match_threshold"] = minScore,
                ["match_count"] = topK
            };
```
Replacement 2a:
```csharp
        public async Task<(List<RagSearchResult> results, string error)> QueryAsync(float[] queryEmbedding, int topK, float minScore, string apiKeyOverride = null, RagTenantFilter filter = null)
        {
            if (queryEmbedding == null || queryEmbedding.Length == 0)
            {
                return (new List<RagSearchResult>(), "Query embedding is null or empty.");
            }

            string apiKey = ResolveApiKey(apiKeyOverride);
            if (string.IsNullOrWhiteSpace(apiKey))
            {
                return (null, "Supabase API key is missing. Set runtimeApiKey in RagConfig or provide apiKeyOverride.");
            }

            string baseRestUrl = GetBaseRestUrl();
            if (string.IsNullOrWhiteSpace(baseRestUrl))
            {
                return (null, "Supabase database URI is missing. Set databaseUri in RagConfig.");
            }

            string rpcName = GetRpcFunctionName();
            string endpoint = $"{baseRestUrl}/rpc/{rpcName}";

            var queryArray = new JArray();
            for (int i = 0; i < queryEmbedding.Length; i++)
            {
                queryArray.Add(queryEmbedding[i]);
            }

            int rpcCount = (filter != null && !filter.IsEmpty) ? Math.Max(topK * 4, topK) : topK;
            var requestBody = new JObject
            {
                ["query_embedding"] = queryArray,
                ["match_threshold"] = minScore,
                ["match_count"] = rpcCount
            };
```

Target 2b (line 216):
```csharp
                return ParseQueryResults(responseText, minScore, topK);
```
Replacement 2b:
```csharp
                var parsed = ParseQueryResults(responseText, minScore, rpcCount);
                if (parsed.results != null && filter != null && !filter.IsEmpty)
                {
                    parsed.results.RemoveAll(r => r?.chunk == null || !filter.Matches(r.chunk));
                    if (parsed.results.Count > topK) parsed.results.RemoveRange(topK, parsed.results.Count - topK);
                }
                return parsed;
```

Target 3 (lines 431–453):
```csharp
        public async Task<(List<DocumentChunk> chunks, string error)> ExportAllAsync(string apiKeyOverride = null)
        {
            var all = new List<DocumentChunk>();
            string apiKey = ResolveApiKey(apiKeyOverride);
            if (string.IsNullOrWhiteSpace(apiKey))
            {
                return (all, "Supabase API key is missing. Set runtimeApiKey in RagConfig or provide apiKeyOverride.");
            }

            string baseRestUrl = GetBaseRestUrl();
            if (string.IsNullOrWhiteSpace(baseRestUrl))
            {
                return (all, "Supabase database URI is missing. Set databaseUri in RagConfig.");
            }

            string tableName = GetTableName();
            const int pageSize = 500;

            for (int page = 0; page < 100; page++)
            {
                int offset = page * pageSize;
                string endpoint = $"{baseRestUrl}/{tableName}?select=id,document_id,source_name,chunk_index,content,metadata,embedding&order=id.asc&limit={pageSize}&offset={offset}";
```
Replacement 3:
```csharp
        public async Task<(List<DocumentChunk> chunks, string error)> ExportAllAsync(string apiKeyOverride = null, RagTenantFilter filter = null)
        {
            var all = new List<DocumentChunk>();
            string apiKey = ResolveApiKey(apiKeyOverride);
            if (string.IsNullOrWhiteSpace(apiKey))
            {
                return (all, "Supabase API key is missing. Set runtimeApiKey in RagConfig or provide apiKeyOverride.");
            }

            string baseRestUrl = GetBaseRestUrl();
            if (string.IsNullOrWhiteSpace(baseRestUrl))
            {
                return (all, "Supabase database URI is missing. Set databaseUri in RagConfig.");
            }

            string tableName = GetTableName();
            const int pageSize = 500;
            string tenantQuery = string.Empty;
            if (filter != null && !filter.IsEmpty)
            {
                if (!string.IsNullOrWhiteSpace(filter.corporationCode))
                    tenantQuery += "&metadata->>corporation_code=eq." + Uri.EscapeDataString(filter.corporationCode.Trim().ToUpperInvariant());
                if (!string.IsNullOrWhiteSpace(filter.factoryCode))
                    tenantQuery += "&metadata->>factory_code=eq." + Uri.EscapeDataString(filter.factoryCode.Trim().ToUpperInvariant());
            }

            for (int page = 0; page < 100; page++)
            {
                int offset = page * pageSize;
                string endpoint = $"{baseRestUrl}/{tableName}?select=id,document_id,source_name,chunk_index,content,metadata,embedding{tenantQuery}&order=id.asc&limit={pageSize}&offset={offset}";
```

---

#### Step 4.6 — Update `RagLocalIndex.cs` (`FileVersion = 2` + Document Manifest Builder)
In `d:\ThisPC\Documents\ArtureUnity\Arture-AR-6000.4.0f1\Packages\com.convai.openai\Runtime\RAG\Providers\RagLocalIndex.cs`:

1. Lines 12–21 & 49–51:
Target:
```csharp
    public sealed class RagIndexEntry
    {
        public string id;
        public string documentId;
        public string sourceName;
        public int chunkIndex;
        public string text;
        public string metadataJson;
        public float[] vector;
    }
```
Replacement:
```csharp
    public sealed class RagIndexEntry
    {
        public string id;
        public string documentId;
        public string sourceName;
        public int chunkIndex;
        public string text;
        public string metadataJson;
        public string corporationCode;
        public string factoryCode;
        public string tags;
        public string documentSummary;
        public float[] vector;
    }
```

Target (line 50):
```csharp
        private const int FileVersion = 1;
```
Replacement:
```csharp
        private const int FileVersion = 2;
```

2. Add `GetDocumentManifest()` right after `GetEntry` (lines 75–81) and include `tags` inside lexical tokenization (line 104):
Target:
```csharp
        /// <summary>Returns the entry at <paramref name="index"/>.</summary>
        public RagIndexEntry GetEntry(int index)
        {
            return _entries[index];
        }
```
Replacement:
```csharp
        /// <summary>Returns the entry at <paramref name="index"/>.</summary>
        public RagIndexEntry GetEntry(int index)
        {
            return _entries[index];
        }

        /// <summary>
        /// Builds a deduplicated manifest of all loaded manuals/files, tags, and summaries for AI Memory injection.
        /// </summary>
        public List<RagDocumentManifestEntry> GetDocumentManifest()
        {
            var map = new Dictionary<string, RagDocumentManifestEntry>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < _entries.Length; i++)
            {
                var e = _entries[i];
                if (e == null) continue;
                string key = string.IsNullOrWhiteSpace(e.sourceName) ? (e.documentId ?? $"doc_{i}") : e.sourceName.Trim();
                if (!map.TryGetValue(key, out var item))
                {
                    string fallbackSummary = !string.IsNullOrWhiteSpace(e.documentSummary)
                        ? e.documentSummary.Trim()
                        : (!string.IsNullOrWhiteSpace(e.text)
                            ? e.text.Replace('\n', ' ').Trim().Substring(0, Math.Min(140, e.text.Trim().Length))
                            : string.Empty);
                    item = new RagDocumentManifestEntry
                    {
                        sourceName = key,
                        corporationCode = e.corporationCode ?? string.Empty,
                        factoryCode = e.factoryCode ?? string.Empty,
                        tags = e.tags ?? string.Empty,
                        summary = fallbackSummary,
                        chunkCount = 0
                    };
                    map[key] = item;
                }
                else
                {
                    if (string.IsNullOrWhiteSpace(item.tags) && !string.IsNullOrWhiteSpace(e.tags)) item.tags = e.tags.Trim();
                    if (string.IsNullOrWhiteSpace(item.summary) && !string.IsNullOrWhiteSpace(e.documentSummary)) item.summary = e.documentSummary.Trim();
                }
                item.chunkCount++;
            }
            return new List<RagDocumentManifestEntry>(map.Values);
        }
```

Target (line 104):
```csharp
                var tokens = Tokenize((e.sourceName ?? string.Empty) + " " + (e.text ?? string.Empty));
```
Replacement:
```csharp
                var tokens = Tokenize((e.sourceName ?? string.Empty) + " " + (e.tags ?? string.Empty) + " " + (e.text ?? string.Empty));
```

3. Update binary `Save` & `Load` (lines 270–328) to serialize/deserialize `corporationCode`, `factoryCode`, `tags`, `documentSummary`:
Target:
```csharp
                    var e = entries[i];
                    w.Write(e.id ?? string.Empty);
                    w.Write(e.documentId ?? string.Empty);
                    w.Write(e.sourceName ?? string.Empty);
                    w.Write(e.chunkIndex);
                    w.Write(e.text ?? string.Empty);
                    w.Write(e.metadataJson ?? string.Empty);
                    int vl = e.vector != null ? e.vector.Length : 0;
```
Replacement:
```csharp
                    var e = entries[i];
                    w.Write(e.id ?? string.Empty);
                    w.Write(e.documentId ?? string.Empty);
                    w.Write(e.sourceName ?? string.Empty);
                    w.Write(e.chunkIndex);
                    w.Write(e.text ?? string.Empty);
                    w.Write(e.metadataJson ?? string.Empty);
                    w.Write(e.corporationCode ?? string.Empty);
                    w.Write(e.factoryCode ?? string.Empty);
                    w.Write(e.tags ?? string.Empty);
                    w.Write(e.documentSummary ?? string.Empty);
                    int vl = e.vector != null ? e.vector.Length : 0;
```

Target (`Load` loop lines 311–321):
```csharp
                        var e = new RagIndexEntry();
                        e.id = r.ReadString();
                        e.documentId = r.ReadString();
                        e.sourceName = r.ReadString();
                        e.chunkIndex = r.ReadInt32();
                        e.text = r.ReadString();
                        e.metadataJson = r.ReadString();
                        int vl = r.ReadInt32();
```
Replacement:
```csharp
                        var e = new RagIndexEntry();
                        e.id = r.ReadString();
                        e.documentId = r.ReadString();
                        e.sourceName = r.ReadString();
                        e.chunkIndex = r.ReadInt32();
                        e.text = r.ReadString();
                        e.metadataJson = r.ReadString();
                        e.corporationCode = r.ReadString();
                        e.factoryCode = r.ReadString();
                        e.tags = r.ReadString();
                        e.documentSummary = r.ReadString();
                        int vl = r.ReadInt32();
```

---

#### Step 4.7 — Update `RagLocalCache.cs` & `RagConversationBridge.cs`

In `d:\ThisPC\Documents\ArtureUnity\Arture-AR-6000.4.0f1\Packages\com.convai.openai\Runtime\RAG\RuntimeBridge\RagLocalCache.cs`:
1. Lines 28–43: add `OnCacheReady` event and `GetDocumentManifest()`:
Target:
```csharp
        /// <summary>Human readable state: idle, loading, ready (disk), ready (remote), unavailable, empty.</summary>
        public string Status { get; private set; } = "idle";
```
Replacement:
```csharp
        /// <summary>Fired whenever the in-memory index finishes loading from disk, syncing from remote, or clearing.</summary>
        public event Action OnCacheReady;

        /// <summary>Returns the manifest of manuals currently loaded for this corporation + factory.</summary>
        public IReadOnlyList<RagDocumentManifestEntry> GetDocumentManifest()
        {
            var i = _index;
            return i != null ? i.GetDocumentManifest() : (IReadOnlyList<RagDocumentManifestEntry>)Array.Empty<RagDocumentManifestEntry>();
        }

        /// <summary>Human readable state: idle, loading, ready (disk), ready (remote), unavailable, empty.</summary>
        public string Status { get; private set; } = "idle";
```

2. Lines 62–116 (Tenant-scoped fingerprint, filtered remote pull, delete stale `.bin` on empty remote, fire `OnCacheReady`):
Target:
```csharp
            _fingerprint = _config.backendType + "|" + _config.GetEffectiveDatabaseUri() + "|" +
                           _config.GetEffectiveCollectionOrTable() + "|" + _config.dimensions + "|" + _config.embeddingModel;
            _cachePath = Path.Combine(Application.persistentDataPath, "rag_cache_" + HashHex(_fingerprint) + ".bin");

            string path = _cachePath;
            string fp = _fingerprint;
            bool persist = _config.persistLocalCacheToDisk;
            var sw = Stopwatch.StartNew();
            Status = "loading";

            if (persist)
            {
                var onDisk = await Task.Run(() => RagLocalIndex.Load(path, fp));
                if (onDisk != null && onDisk.Count > 0)
                {
                    _index = await Task.Run(() => new RagLocalIndex(onDisk));
                    Status = "ready (disk)";
                    Debug.Log($"[OpenAI.RAG] Local cache loaded from disk: {_index.Count} chunk(s) in {sw.ElapsedMilliseconds} ms.");
                }
            }

            // Always refresh from the remote store (stale-while-revalidate).
            var (chunks, error) = await exporter.ExportAllAsync();
            if (!string.IsNullOrEmpty(error))
            {
                Debug.LogWarning($"[OpenAI.RAG] Local cache refresh failed: {error}");
                Status = IsReady ? "ready (disk, refresh failed)" : "unavailable";
            }
            else if (chunks == null || chunks.Count == 0)
            {
                Debug.LogWarning("[OpenAI.RAG] Remote knowledge base returned no chunks; local cache is empty.");
                _index = null;
                Status = "empty";
            }
            else
            {
                var entries = ToEntries(chunks);
                var index = await Task.Run(() => new RagLocalIndex(entries));
                _index = index;
                Status = "ready (remote)";
                Debug.Log($"[OpenAI.RAG] Local cache synced from remote: {index.Count} chunk(s) in {sw.ElapsedMilliseconds} ms.");

                if (persist)
                {
                    var snapshot = index.Entries;
                    await Task.Run(() =>
                    {
                        try { RagLocalIndex.Save(path, fp, snapshot); }
                        catch (Exception ex) { Debug.LogWarning($"[OpenAI.RAG] Could not write local cache file: {ex.Message}"); }
                    });
                }
            }

            await WarmUpAsync(embedder);
```
Replacement:
```csharp
            var tenantFilter = _config.GetEffectiveTenantFilter();
            string tenantKey = tenantFilter != null ? tenantFilter.FingerprintKey : "ALL";
            _fingerprint = _config.backendType + "|" + _config.GetEffectiveDatabaseUri() + "|" +
                           _config.GetEffectiveCollectionOrTable() + "|" + _config.dimensions + "|" + _config.embeddingModel + "|" + tenantKey;
            _cachePath = Path.Combine(Application.persistentDataPath, "rag_cache_" + HashHex(_fingerprint) + ".bin");

            string path = _cachePath;
            string fp = _fingerprint;
            bool persist = _config.persistLocalCacheToDisk;
            var sw = Stopwatch.StartNew();
            Status = "loading";

            if (persist)
            {
                var onDisk = await Task.Run(() => RagLocalIndex.Load(path, fp));
                if (onDisk != null && onDisk.Count > 0)
                {
                    _index = await Task.Run(() => new RagLocalIndex(onDisk));
                    Status = "ready (disk)";
                    Debug.Log($"[OpenAI.RAG] Local cache loaded from disk ({tenantKey}): {_index.Count} chunk(s) in {sw.ElapsedMilliseconds} ms.");
                    OnCacheReady?.Invoke();
                }
            }

            // Always refresh from the remote store filtered by worker's corporation + factory.
            var (chunks, error) = await exporter.ExportAllAsync(null, tenantFilter);
            if (!string.IsNullOrEmpty(error))
            {
                Debug.LogWarning($"[OpenAI.RAG] Local cache refresh failed: {error}");
                Status = IsReady ? "ready (disk, refresh failed)" : "unavailable";
            }
            else if (chunks == null || chunks.Count == 0)
            {
                Debug.LogWarning($"[OpenAI.RAG] Remote knowledge base returned no chunks for tenant '{tenantKey}'; clearing local cache.");
                _index = null;
                Status = "empty";
                if (persist && File.Exists(path))
                {
                    try { File.Delete(path); } catch (Exception ex) { Debug.LogWarning($"[OpenAI.RAG] Could not remove stale cache file: {ex.Message}"); }
                }
                OnCacheReady?.Invoke();
            }
            else
            {
                var entries = ToEntries(chunks);
                var index = await Task.Run(() => new RagLocalIndex(entries));
                _index = index;
                Status = "ready (remote)";
                Debug.Log($"[OpenAI.RAG] Local cache synced from remote ({tenantKey}): {index.Count} chunk(s) in {sw.ElapsedMilliseconds} ms.");

                if (persist)
                {
                    var snapshot = index.Entries;
                    await Task.Run(() =>
                    {
                        try { RagLocalIndex.Save(path, fp, snapshot); }
                        catch (Exception ex) { Debug.LogWarning($"[OpenAI.RAG] Could not write local cache file: {ex.Message}"); }
                    });
                }

                OnCacheReady?.Invoke();
            }

            await WarmUpAsync(embedder);
```

3. Lines 207–237 (`ToEntries` and `ToResults` inside `RagLocalCache.cs`):
Target:
```csharp
        private static List<RagIndexEntry> ToEntries(List<DocumentChunk> chunks)
        {
            var entries = new List<RagIndexEntry>(chunks.Count);
            foreach (var c in chunks)
            {
                if (c == null || string.IsNullOrWhiteSpace(c.text)) continue;
                entries.Add(new RagIndexEntry
                {
                    id = c.id,
                    documentId = c.documentId,
                    sourceName = c.sourceName,
                    chunkIndex = c.chunkIndex,
                    text = c.text,
                    metadataJson = c.metadataJson,
                    vector = c.embedding
                });
            }
            return entries;
        }

        private static List<RagSearchResult> ToResults(RagLocalIndex index, List<RagIndexHit> hits, bool lexical)
        {
            var results = new List<RagSearchResult>(hits.Count);
            foreach (var h in hits)
            {
                var e = index.GetEntry(h.index);
                var chunk = new DocumentChunk(e.id, e.documentId, e.sourceName, e.chunkIndex, e.text, null, e.metadataJson);
                results.Add(new RagSearchResult(chunk, lexical ? Mathf.Clamp01(h.Coverage) : h.score));
            }
            return results;
        }
```
Replacement:
```csharp
        private static List<RagIndexEntry> ToEntries(List<DocumentChunk> chunks)
        {
            var entries = new List<RagIndexEntry>(chunks.Count);
            foreach (var c in chunks)
            {
                if (c == null || string.IsNullOrWhiteSpace(c.text)) continue;
                c.HydrateTenantFromMetadataJson();
                entries.Add(new RagIndexEntry
                {
                    id = c.id,
                    documentId = c.documentId,
                    sourceName = c.sourceName,
                    chunkIndex = c.chunkIndex,
                    text = c.text,
                    metadataJson = c.metadataJson,
                    corporationCode = c.corporationCode,
                    factoryCode = c.factoryCode,
                    tags = c.tags,
                    documentSummary = c.documentSummary,
                    vector = c.embedding
                });
            }
            return entries;
        }

        private static List<RagSearchResult> ToResults(RagLocalIndex index, List<RagIndexHit> hits, bool lexical)
        {
            var results = new List<RagSearchResult>(hits.Count);
            foreach (var h in hits)
            {
                var e = index.GetEntry(h.index);
                var chunk = new DocumentChunk(e.id, e.documentId, e.sourceName, e.chunkIndex, e.text, null, e.metadataJson, e.corporationCode, e.factoryCode, e.tags, e.documentSummary);
                results.Add(new RagSearchResult(chunk, lexical ? Mathf.Clamp01(h.Coverage) : h.score));
            }
            return results;
        }
```

In `d:\ThisPC\Documents\ArtureUnity\Arture-AR-6000.4.0f1\Packages\com.convai.openai\Runtime\RAG\RuntimeBridge\RagConversationBridge.cs`:
1. Lines 54–60 (Add manifest event & helper):
Target:
```csharp
        /// <summary>
        /// Instant in-memory retrieval cache. Null until Register() runs or when the backend cannot be mirrored.
        /// </summary>
        public RagLocalCache LocalCache => _cache;
```
Replacement:
```csharp
        public event Action<IReadOnlyList<RagDocumentManifestEntry>> OnKnowledgeManifestReady;

        /// <summary>
        /// Instant in-memory retrieval cache. Null until Register() runs or when the backend cannot be mirrored.
        /// </summary>
        public RagLocalCache LocalCache => _cache;

        public IReadOnlyList<RagDocumentManifestEntry> GetKnowledgeManifest()
        {
            return _cache != null ? _cache.GetDocumentManifest() : (IReadOnlyList<RagDocumentManifestEntry>)Array.Empty<RagDocumentManifestEntry>();
        }
```
2. Lines 319–324 (`StartLocalCache`):
Target:
```csharp
            var cache = new RagLocalCache(ragConfig);
            _cache = cache;
            try
            {
                await cache.InitializeAsync(_provider, _embeddingClient);
            }
```
Replacement:
```csharp
            var cache = new RagLocalCache(ragConfig);
            cache.OnCacheReady += () => OnKnowledgeManifestReady?.Invoke(GetKnowledgeManifest());
            _cache = cache;
            try
            {
                await cache.InitializeAsync(_provider, _embeddingClient);
            }
```

3. Lines 482–486 (`QueryProviderAsync`):
Target:
```csharp
            var (results, queryErr) = await _provider.QueryAsync(
                embedding,
                ragConfig.topK,
                ragConfig.similarityThreshold
            );
```
Replacement:
```csharp
            var (results, queryErr) = await _provider.QueryAsync(
                embedding,
                ragConfig.topK,
                ragConfig.similarityThreshold,
                null,
                ragConfig.GetEffectiveTenantFilter()
            );
```

---

#### Step 4.8 — Update Editor `RagIngestionPipeline.cs` & `RagKnowledgeBaseWindow.cs`

1. In `d:\ThisPC\Documents\ArtureUnity\Arture-AR-6000.4.0f1\Packages\com.convai.openai\Editor\RAG\RagIngestionPipeline.cs` (lines 16–32 & 140–156):
Add `RagIngestionMetadata` class & overload while keeping existing 4-arg signature backwards compatible:

Target (lines 16–31):
```csharp
    public static class RagIngestionPipeline
    {
        /// <summary>
        /// Ingests a collection of document files or directory paths into the vector database.
        /// </summary>
        /// <param name="config">The active RAG configuration asset.</param>
        /// <param name="filePaths">List of file or directory paths to ingest.</param>
        /// <param name="adminApiKeyOverride">Optional admin/write API key for cloud databases.</param>
        /// <param name="onProgress">Progress callback reporting normalized progress (0.0 to 1.0) and status message.</param>
        /// <returns>A tuple of (files processed count, chunks uploaded count, error message if any).</returns>
        public static async Task<(int filesProcessed, int chunksUploaded, string error)> IngestFilesAsync(
            RagConfig config,
            IReadOnlyList<string> filePaths,
            string adminApiKeyOverride = null,
            Action<float, string> onProgress = null)
```
Replacement:
```csharp
    public sealed class RagIngestionMetadata
    {
        public string corporationCode;
        public string factoryCode;
        public string tags;
        public string documentSummary;
    }

    public static class RagIngestionPipeline
    {
        public static Task<(int filesProcessed, int chunksUploaded, string error)> IngestFilesAsync(
            RagConfig config,
            IReadOnlyList<string> filePaths,
            string adminApiKeyOverride = null,
            Action<float, string> onProgress = null)
        {
            return IngestFilesAsync(config, filePaths, null, adminApiKeyOverride, onProgress);
        }

        public static async Task<(int filesProcessed, int chunksUploaded, string error)> IngestFilesAsync(
            RagConfig config,
            IReadOnlyList<string> filePaths,
            RagIngestionMetadata ingestionMetadata,
            string adminApiKeyOverride = null,
            Action<float, string> onProgress = null)
```

Target (lines 140–156):
```csharp
                List<DocumentChunk> chunks;
                try
                {
                    chunks = RecursiveTextSplitter.SplitDocument(filePath, rawText, chunkSize, chunkOverlap);
                }
                catch (Exception ex)
                {
                    Debug.LogError($"[RagIngestionPipeline] Error splitting text for '{fileName}': {ex.Message}");
                    continue;
                }

                if (chunks != null && chunks.Count > 0)
                {
                    allChunks.AddRange(chunks);
                    filesProcessed++;
                }
```
Replacement:
```csharp
                List<DocumentChunk> chunks;
                try
                {
                    chunks = RecursiveTextSplitter.SplitDocument(filePath, rawText, chunkSize, chunkOverlap);
                }
                catch (Exception ex)
                {
                    Debug.LogError($"[RagIngestionPipeline] Error splitting text for '{fileName}': {ex.Message}");
                    continue;
                }

                if (chunks != null && chunks.Count > 0)
                {
                    string corpCode = !string.IsNullOrWhiteSpace(ingestionMetadata?.corporationCode)
                        ? ingestionMetadata.corporationCode.Trim().ToUpperInvariant()
                        : config.GetEffectiveCorporationCode();
                    string facCode = !string.IsNullOrWhiteSpace(ingestionMetadata?.factoryCode)
                        ? ingestionMetadata.factoryCode.Trim().ToUpperInvariant()
                        : config.GetEffectiveFactoryCode();
                    string docTags = ingestionMetadata?.tags?.Trim() ?? string.Empty;
                    string summary = !string.IsNullOrWhiteSpace(ingestionMetadata?.documentSummary)
                        ? ingestionMetadata.documentSummary.Trim()
                        : BuildAutoSummary(fileName, rawText);

                    for (int cIdx = 0; cIdx < chunks.Count; cIdx++)
                    {
                        var ch = chunks[cIdx];
                        ch.corporationCode = corpCode;
                        ch.factoryCode = facCode;
                        ch.tags = docTags;
                        ch.documentSummary = summary;
                        ch.metadataJson = ch.BuildMergedMetadataJson();
                    }

                    allChunks.AddRange(chunks);
                    filesProcessed++;
                }
```
Add `BuildAutoSummary` helper right before `IngestFileAsync` (line 218):
```csharp
        private static string BuildAutoSummary(string fileName, string rawText)
        {
            if (string.IsNullOrWhiteSpace(rawText)) return fileName ?? string.Empty;
            string cleaned = rawText.Replace("\r", " ").Replace("\n", " ").Trim();
            while (cleaned.Contains("  ")) cleaned = cleaned.Replace("  ", " ");
            return cleaned.Length > 140 ? cleaned.Substring(0, 140).TrimEnd() + "..." : cleaned;
        }
```

2. In `d:\ThisPC\Documents\ArtureUnity\Arture-AR-6000.4.0f1\Packages\com.convai.openai\Editor\RAG\RagKnowledgeBaseWindow.cs`:

Target 1 (lines 40–45):
```csharp
        // Tab 1: Ingestion State
        private Vector2 _ingestionScroll;
        private Vector2 _stagedFilesScroll;
        private readonly List<string> _stagedFiles = new List<string>();
        private bool _isIngesting;
```
Replacement 1:
```csharp
        // Tab 1: Ingestion State
        private Vector2 _ingestionScroll;
        private Vector2 _stagedFilesScroll;
        private readonly List<string> _stagedFiles = new List<string>();
        private bool _isIngesting;
        private string _corpCodeInput;
        private string _factoryCodeInput;
        private string _tagsInput = "";
        private string _summaryInput = "";
```

Target 2 (lines 475–486):
```csharp
            using (new EditorGUILayout.VerticalScope(GUI.skin.box))
            {
                EditorGUILayout.LabelField("Chunking Parameters (Configured in RagConfig)", EditorStyles.miniBoldLabel);
                using (new EditorGUILayout.HorizontalScope())
                {
                    activeConfig.chunkSize = EditorGUILayout.IntSlider("Chunk Size", activeConfig.chunkSize, 100, 3000);
                    activeConfig.chunkOverlap = EditorGUILayout.IntSlider("Overlap", activeConfig.chunkOverlap, 0, 500);
                    activeConfig.embeddingBatchSize = EditorGUILayout.IntSlider("Batch Size", activeConfig.embeddingBatchSize, 1, 100);
                }
                if (GUI.changed) EditorUtility.SetDirty(activeConfig);
            }
```
Replacement 2:
```csharp
            if (_corpCodeInput == null) _corpCodeInput = activeConfig.GetEffectiveCorporationCode();
            if (_factoryCodeInput == null) _factoryCodeInput = activeConfig.GetEffectiveFactoryCode();

            using (new EditorGUILayout.VerticalScope(GUI.skin.box))
            {
                EditorGUILayout.LabelField("Tenant & Document Metadata (Tagged onto every uploaded chunk)", EditorStyles.miniBoldLabel);
                _corpCodeInput = EditorGUILayout.TextField("Corporation Code", _corpCodeInput ?? string.Empty).Trim().ToUpperInvariant();
                _factoryCodeInput = EditorGUILayout.TextField("Factory Code", _factoryCodeInput ?? string.Empty).Trim().ToUpperInvariant();
                _tagsInput = EditorGUILayout.TextField("Tags (comma-separated)", _tagsInput ?? string.Empty);
                _summaryInput = EditorGUILayout.TextField("Doc Summary (optional)", _summaryInput ?? string.Empty);
            }

            EditorGUILayout.Space(6);

            using (new EditorGUILayout.VerticalScope(GUI.skin.box))
            {
                EditorGUILayout.LabelField("Chunking Parameters (Configured in RagConfig)", EditorStyles.miniBoldLabel);
                using (new EditorGUILayout.HorizontalScope())
                {
                    activeConfig.chunkSize = EditorGUILayout.IntSlider("Chunk Size", activeConfig.chunkSize, 100, 3000);
                    activeConfig.chunkOverlap = EditorGUILayout.IntSlider("Overlap", activeConfig.chunkOverlap, 0, 500);
                    activeConfig.embeddingBatchSize = EditorGUILayout.IntSlider("Batch Size", activeConfig.embeddingBatchSize, 1, 100);
                }
                if (GUI.changed) EditorUtility.SetDirty(activeConfig);
            }
```

Target 3 (lines 649–653):
```csharp
                var (filesProcessed, chunksUploaded, error) = await RagIngestionPipeline.IngestFilesAsync(
                    activeConfig,
                    _stagedFiles.ToArray(),
                    effectiveAdminKey,
```
Replacement 3:
```csharp
                var ingestionMeta = new RagIngestionMetadata
                {
                    corporationCode = string.IsNullOrWhiteSpace(_corpCodeInput) ? activeConfig.GetEffectiveCorporationCode() : _corpCodeInput,
                    factoryCode = string.IsNullOrWhiteSpace(_factoryCodeInput) ? activeConfig.GetEffectiveFactoryCode() : _factoryCodeInput,
                    tags = _tagsInput,
                    documentSummary = _summaryInput
                };
                var (filesProcessed, chunksUploaded, error) = await RagIngestionPipeline.IngestFilesAsync(
                    activeConfig,
                    _stagedFiles.ToArray(),
                    ingestionMeta,
                    effectiveAdminKey,
```

---

### PHASE 5: Unity Serverless Transcript Uploader & 1-Call / 2-Call AI Memory Routing

#### Step 5.1 — Update `Packages/com.convai.openai/Runtime/Scripts/RealtimeConversationManager.cs`
1. Expose `ToolCallCompleted` event (lines 52–61):
Target:
```csharp
        public UnityEvent<string> onConnectionState;
        public UnityEvent<string> onKnowledgeStatus;
```
Replacement:
```csharp
        public UnityEvent<string> onConnectionState;
        public UnityEvent<string> onKnowledgeStatus;
        public event Action<string, string, string, string> ToolCallCompleted;
```

2. Automatically ensure `ConversationTranscriptUploader` is attached when direct serverless sync is configured (`EnsureRagBridge`, lines 111–137):
Target:
```csharp
        private void Awake()
        {
            PrewarmCloudRelay();
            EnsureRagBridge();
        }
```
Replacement:
```csharp
        private void Awake()
        {
            PrewarmCloudRelay();
            EnsureRagBridge();
            EnsureTranscriptUploader();
        }

        private void EnsureTranscriptUploader()
        {
            if (config == null || string.IsNullOrWhiteSpace(config.websiteApiBaseUrl)) return;
            if (GetComponent<ConversationTranscriptUploader>() == null)
            {
                gameObject.AddComponent<ConversationTranscriptUploader>();
            }
        }
```

3. Fire `ToolCallCompleted` inside `ExecuteToolCallIfReady` (line 778):
Target:
```csharp
                await SendToolOutputAndContinue(callId, outputStr, sourceSocket, generation);
            }
```
Replacement:
```csharp
                await SendToolOutputAndContinue(callId, outputStr, sourceSocket, generation);
                try
                {
                    ToolCallCompleted?.Invoke(callId, toolName, args.ToString(Formatting.None), outputStr);
                }
                catch (Exception hookEx)
                {
                    Debug.LogWarning($"[OpenAI] ToolCallCompleted listener exception: {hookEx.Message}");
                }
            }
```

---

#### Step 5.2 — Create `d:\ThisPC\Documents\ArtureUnity\Arture-AR-6000.4.0f1\Packages\com.convai.openai\Runtime\Scripts\ConversationTranscriptUploader.cs`
```csharp
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;
using UnityEngine.Networking;
using OpenAI.RAG;

namespace OpenAI
{
    /// <summary>
    /// Buffers conversation transcripts, tool executions, and RAG lookups in Direct OpenAI mode
    /// and uploads them periodically (plus on shutdown) to serverless arture-appsite /api/conversations/ingest.
    /// Failed/offline payloads are spooled to persistentDataPath and retried automatically on next startup.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class ConversationTranscriptUploader : MonoBehaviour
    {
        private RealtimeConversationManager _manager;
        private RagConversationBridge _ragBridge;

        private string _conversationId;
        private DateTime _startedAtUtc;
        private int _sequence;
        private readonly List<JObject> _pendingEvents = new List<JObject>();
        private float _nextSyncTime;
        private bool _flushing;
        private string _pendingDir;

        private void Awake()
        {
            _manager = GetComponent<RealtimeConversationManager>() ?? FindAnyObjectByType<RealtimeConversationManager>();
            _ragBridge = GetComponent<RagConversationBridge>() ?? FindAnyObjectByType<RagConversationBridge>();
            _conversationId = Guid.NewGuid().ToString();
            _startedAtUtc = DateTime.UtcNow;
            _pendingDir = Path.Combine(Application.persistentDataPath, "pending_transcripts");
        }

        private void OnEnable()
        {
            if (_manager != null)
            {
                _manager.onUserTranscript.AddListener(HandleUserTranscript);
                _manager.AgentItemFinished += HandleAgentItemFinished;
                _manager.ToolCallCompleted += HandleToolCallCompleted;
            }
            if (_ragBridge != null)
            {
                _ragBridge.onRagQueryStarted.AddListener(HandleRagQueryStarted);
                _ragBridge.onRagResultsReceived.AddListener(HandleRagResults);
            }
            float interval = _manager?.Config != null ? Mathf.Max(15f, _manager.Config.transcriptSyncIntervalSeconds) : 120f;
            _nextSyncTime = Time.realtimeSinceStartup + interval;
            StartCoroutine(RetrySpooledBatchesCoroutine());
        }

        private void OnDisable()
        {
            if (_manager != null)
            {
                _manager.onUserTranscript.RemoveListener(HandleUserTranscript);
                _manager.AgentItemFinished -= HandleAgentItemFinished;
                _manager.ToolCallCompleted -= HandleToolCallCompleted;
            }
            if (_ragBridge != null)
            {
                _ragBridge.onRagQueryStarted.RemoveListener(HandleRagQueryStarted);
                _ragBridge.onRagResultsReceived.RemoveListener(HandleRagResults);
            }
            FlushSyncOrSpool("session_disabled");
        }

        private void OnApplicationQuit()
        {
            FlushSyncOrSpool("application_quit");
        }

        private void Update()
        {
            if (_manager == null || _manager.Config == null || string.IsNullOrWhiteSpace(_manager.Config.websiteApiBaseUrl))
                return;

            if (Time.realtimeSinceStartup >= _nextSyncTime && _pendingEvents.Count > 0 && !_flushing)
            {
                float interval = Mathf.Max(15f, _manager.Config.transcriptSyncIntervalSeconds);
                _nextSyncTime = Time.realtimeSinceStartup + interval;
                StartCoroutine(UploadBatchCoroutine(BuildPayload("active", null), clearBuffered: true));
            }
        }

        private void HandleUserTranscript(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return;
            QueueEvent(new JObject
            {
                ["eventKey"] = $"user:{++_sequence}",
                ["sequence"] = _sequence,
                ["kind"] = "transcript",
                ["occurredAt"] = DateTime.UtcNow.ToString("o"),
                ["status"] = "completed",
                ["role"] = "user",
                ["text"] = text.Trim()
            });
        }

        private void HandleAgentItemFinished(string itemId, string transcript, bool incomplete)
        {
            if (string.IsNullOrWhiteSpace(transcript)) return;
            string key = !string.IsNullOrWhiteSpace(itemId) ? $"assistant:{itemId}" : $"assistant:{_sequence + 1}";
            QueueEvent(new JObject
            {
                ["eventKey"] = key,
                ["sequence"] = ++_sequence,
                ["kind"] = "transcript",
                ["occurredAt"] = DateTime.UtcNow.ToString("o"),
                ["status"] = incomplete ? "interrupted" : "completed",
                ["role"] = "assistant",
                ["text"] = transcript.Trim()
            });
        }

        private void HandleToolCallCompleted(string callId, string toolName, string argsJson, string resultJson)
        {
            JToken parsedArgs = ParseOrString(argsJson);
            JToken parsedResult = ParseOrString(resultJson);
            QueueEvent(new JObject
            {
                ["eventKey"] = $"tool:{(!string.IsNullOrEmpty(callId) ? callId : (++_sequence).ToString())}",
                ["sequence"] = ++_sequence,
                ["kind"] = "tool",
                ["occurredAt"] = DateTime.UtcNow.ToString("o"),
                ["status"] = "succeeded",
                ["name"] = toolName ?? "unknown",
                ["callId"] = callId ?? string.Empty,
                ["arguments"] = parsedArgs,
                ["result"] = parsedResult
            });
        }

        private void HandleRagQueryStarted(string query)
        {
            QueueEvent(new JObject
            {
                ["eventKey"] = $"rag_q:{++_sequence}",
                ["sequence"] = _sequence,
                ["kind"] = "knowledge",
                ["occurredAt"] = DateTime.UtcNow.ToString("o"),
                ["status"] = "searching",
                ["query"] = query ?? string.Empty,
                ["backend"] = _ragBridge?.ragConfig != null ? _ragBridge.ragConfig.backendType.ToString() : "local"
            });
        }

        private void HandleRagResults(List<RagSearchResult> results)
        {
            var names = new JArray();
            if (results != null)
            {
                foreach (var r in results)
                {
                    if (r?.chunk != null) names.Add($"{r.chunk.sourceName} (#{r.chunk.chunkIndex}, score {r.score:F2})");
                }
            }
            QueueEvent(new JObject
            {
                ["eventKey"] = $"rag_r:{++_sequence}",
                ["sequence"] = _sequence,
                ["kind"] = "knowledge",
                ["occurredAt"] = DateTime.UtcNow.ToString("o"),
                ["status"] = (results != null && results.Count > 0) ? "retrieved" : "no_sources",
                ["mode"] = _ragBridge?.LocalCache != null && _ragBridge.LocalCache.IsReady ? "local_cache" : "remote_vector",
                ["sources"] = names
            });
        }

        private void QueueEvent(JObject evt)
        {
            _pendingEvents.Add(evt);
        }

        private JObject BuildPayload(string status, string endReason)
        {
            var cfg = _manager != null ? _manager.Config : null;
            var batch = new JArray();
            foreach (var e in _pendingEvents) batch.Add(e);

            return new JObject
            {
                ["conversationId"] = _conversationId,
                ["assetCode"] = !string.IsNullOrWhiteSpace(cfg?.assetCode) ? cfg.assetCode.Trim() : "ATR-DEMO-PUMP-001",
                ["model"] = _manager != null && _manager.Config != null ? "gpt-realtime-2.1-mini" : "gpt-realtime-2.1-mini",
                ["status"] = status,
                ["startedAt"] = _startedAtUtc.ToString("o"),
                ["lastSeenAt"] = DateTime.UtcNow.ToString("o"),
                ["endedAt"] = status == "completed" ? DateTime.UtcNow.ToString("o") : null,
                ["endReason"] = endReason,
                ["corporationCode"] = cfg?.corporationCode ?? "CORP-ARTURE-MFG",
                ["factoryCode"] = cfg?.factoryCode ?? "FAC-PUNE-01",
                ["workerPhone"] = cfg?.workerPhone ?? string.Empty,
                ["workerName"] = cfg?.workerName ?? string.Empty,
                ["taskType"] = !string.IsNullOrWhiteSpace(cfg?.defaultTaskType) ? cfg.defaultTaskType.Trim() : "Maintenance",
                ["events"] = batch
            };
        }

        private IEnumerator UploadBatchCoroutine(JObject payload, bool clearBuffered)
        {
            var cfg = _manager?.Config;
            if (cfg == null || string.IsNullOrWhiteSpace(cfg.websiteApiBaseUrl)) yield break;

            _flushing = true;
            if (clearBuffered) _pendingEvents.Clear();

            string url = cfg.websiteApiBaseUrl.TrimEnd('/') + "/api/conversations/ingest";
            string json = payload.ToString(Formatting.None);
            using (var req = new UnityWebRequest(url, UnityWebRequest.kHttpVerbPOST))
            {
                req.uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(json));
                req.downloadHandler = new DownloadHandlerBuffer();
                req.SetRequestHeader("Content-Type", "application/json");
                if (!string.IsNullOrWhiteSpace(cfg.websiteIngestKey))
                    req.SetRequestHeader("x-arture-ingest-key", cfg.websiteIngestKey.Trim());
                req.timeout = 15;
                yield return req.SendWebRequest();

                if (req.result != UnityWebRequest.Result.Success)
                {
                    Debug.LogWarning($"[Arture.Sync] Transcript batch upload failed ({req.responseCode}): {req.error}. Spooling to disk for retry.");
                    SaveSpoolFile(json);
                }
            }
            _flushing = false;
        }

        private void FlushSyncOrSpool(string reason)
        {
            var cfg = _manager?.Config;
            if (cfg == null || string.IsNullOrWhiteSpace(cfg.websiteApiBaseUrl)) return;
            if (_pendingEvents.Count == 0 && string.IsNullOrEmpty(reason)) return;

            string json = BuildPayload("completed", reason).ToString(Formatting.None);
            _pendingEvents.Clear();
            // On quit/disable, spool reliably to disk first; RetrySpooledBatchesCoroutine uploads cleanly if alive.
            SaveSpoolFile(json);
        }

        private void SaveSpoolFile(string json)
        {
            try
            {
                Directory.CreateDirectory(_pendingDir);
                string file = Path.Combine(_pendingDir, $"{DateTime.UtcNow:yyyyMMddHHmmssfff}_{Guid.NewGuid():N}.json");
                File.WriteAllText(file, json, Encoding.UTF8);
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[Arture.Sync] Could not spool transcript batch: {ex.Message}");
            }
        }

        private IEnumerator RetrySpooledBatchesCoroutine()
        {
            var cfg = _manager?.Config;
            if (cfg == null || string.IsNullOrWhiteSpace(cfg.websiteApiBaseUrl) || !Directory.Exists(_pendingDir)) yield break;

            string[] files = Directory.GetFiles(_pendingDir, "*.json");
            Array.Sort(files, StringComparer.Ordinal);
            string url = cfg.websiteApiBaseUrl.TrimEnd('/') + "/api/conversations/ingest";

            foreach (var file in files)
            {
                string json;
                try { json = File.ReadAllText(file, Encoding.UTF8); }
                catch { continue; }

                using (var req = new UnityWebRequest(url, UnityWebRequest.kHttpVerbPOST))
                {
                    req.uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(json));
                    req.downloadHandler = new DownloadHandlerBuffer();
                    req.SetRequestHeader("Content-Type", "application/json");
                    if (!string.IsNullOrWhiteSpace(cfg.websiteIngestKey))
                        req.SetRequestHeader("x-arture-ingest-key", cfg.websiteIngestKey.Trim());
                    req.timeout = 15;
                    yield return req.SendWebRequest();

                    if (req.result == UnityWebRequest.Result.Success)
                    {
                        try { File.Delete(file); } catch { }
                    }
                    else
                    {
                        break; // Stop retrying if still offline
                    }
                }
            }
        }

        private static JToken ParseOrString(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw)) return JValue.CreateNull();
            try { return JToken.Parse(raw); }
            catch { return new JValue(raw); }
        }
    }
}
```

---

#### Step 5.3 — Update `d:\ThisPC\Documents\ArtureUnity\Arture-AR-6000.4.0f1\Assets\ConvoAI\ConvoAIMicPermissionStarter.cs`
Inject worker/factory/corporation context + loaded manual manifest (`filename`, `tags`, `summary`) into OpenAI AI Memory (`session.update`), refresh dynamically when `RagConversationBridge.OnKnowledgeManifestReady` fires, and add the **1-Call vs 2-Call** routing rule:

1. Lines 1–15 (Import `OpenAI.RAG`):
Target:
```csharp
using OpenAI;
using UnityEngine;
```
Replacement:
```csharp
using OpenAI;
using OpenAI.RAG;
using UnityEngine;
```

2. Lines 110–116 (Add fields for RAG manifest subscription):
Target:
```csharp
    private bool _noPhysicalMicDetected;
```
Replacement:
```csharp
    private bool _noPhysicalMicDetected;
    private RagConversationBridge _ragBridge;
    private volatile bool _manifestRefreshPending;
```

3. Lines 245–261 (`Start` subscribes to `OnKnowledgeManifestReady` and unsubscribes on destroy):
Target:
```csharp
        _conversationManager.onUserSpeaking.AddListener(speaking =>
        {
            if (speaking)
            {
                // Ensure stuck _responseActive flags never block a new user turn
                _responseActiveField?.SetValue(_conversationManager, false);
                _responseCreateSentField?.SetValue(_conversationManager, false);
            }
        });
```
Replacement:
```csharp
        _conversationManager.onUserSpeaking.AddListener(speaking =>
        {
            if (speaking)
            {
                // Ensure stuck _responseActive flags never block a new user turn
                _responseActiveField?.SetValue(_conversationManager, false);
                _responseCreateSentField?.SetValue(_conversationManager, false);
            }
        });

        _ragBridge = FindAnyObjectByType<RagConversationBridge>();
        if (_ragBridge != null)
        {
            _ragBridge.OnKnowledgeManifestReady += HandleKnowledgeManifestReady;
        }
```
4. Lines 348–352 (`Update()`):
Target:
```csharp
        if (!_customSessionConfigured)
        {
            _customSessionConfigured = true;
            UpgradeSessionAndStart24kMic();
        }
```
Replacement:
```csharp
        if (!_customSessionConfigured)
        {
            _customSessionConfigured = true;
            UpgradeSessionAndStart24kMic();
        }

        if (_manifestRefreshPending && _customSessionConfigured)
        {
            _manifestRefreshPending = false;
            SendEnhancedSessionUpdate();
        }
```

5. Lines 836–843 (`OnDestroy()`):
Target:
```csharp
    private void OnDestroy()
    {
        if (!string.IsNullOrEmpty(_micDevice) && Microphone.IsRecording(_micDevice))
        {
            Microphone.End(_micDevice);
        }
    }
}
```
Replacement:
```csharp
    private void HandleKnowledgeManifestReady(IReadOnlyList<RagDocumentManifestEntry> _)
    {
        _manifestRefreshPending = true;
    }

    private void OnDestroy()
    {
        if (_ragBridge != null)
        {
            _ragBridge.OnKnowledgeManifestReady -= HandleKnowledgeManifestReady;
        }
        if (!string.IsNullOrEmpty(_micDevice) && Microphone.IsRecording(_micDevice))
        {
            Microphone.End(_micDevice);
        }
    }
}
```

6. Lines 568–581 (`SendEnhancedSessionUpdate()` adds AI Memory manifest + 1-Call vs 2-Call rule):
Target:
```csharp
        string enhancedInstructions =
            basePrompt.Trim() +
            "\nCRITICAL RULES:" +
            "\n1. Before answering questions about the machine or its parts, call Machine_GetComponents to read the real component identifiers, descriptions, and assigned status. Ground all machine-specific answers in the returned data." +
            "\n2. Whenever the user asks about a component or asks a follow-up question about a component, ALWAYS call Machine_ShowAnswer using the exact component identifier returned by Machine_GetComponents (e.g., Impeller, PumpCasing, ElectricMotor) and a clear, concise plain-text answer." +
            "\n3. Inspect the Machine_ShowAnswer tool response before speaking: check 'highlighted' and 'uiDisplayed'. Never claim the component was highlighted or the label was shown if the corresponding flag is false; if one failed, explain whether the highlight or the UI label had an issue using 'highlightError' or 'uiError'." +
            "\n4. For a standalone warning, alert, or spatial direction that does not require component highlighting, call Machine_ShowMessage with the matching type and concise text. Include an exact component identifier only when the card should be placed above that component. For component Q&A, always use Machine_ShowAnswer instead." +
            "\n5. Inspect Machine_ShowMessage's 'uiDisplayed' and 'uiError' fields before claiming its card appeared." +
            "\n6. When asked to resize/scale, rotate, or move/translate the machine, call Machine_SetScale, Machine_Rotate, or Machine_Translate immediately." +
            "\n7. Speak briskly, clearly, and concisely in English (1-2 short punchy sentences) with an energetic, natural conversational pace." +
            "\n8. For technical questions, troubleshooting procedures, repair manuals, lubrication specs, or maintenance steps, call search_knowledge_base to retrieve factual domain documentation before answering, and summarize the retrieved facts concisely." +
            "\n9. For show individual parts, a walkthrough, or one by one, call Machine_StartComponentTour once. It handles discovery and display. Check highlighted and uiDisplayed, introduce the first part in your own words and explain that the other cards advance automatically. Use Machine_StopComponentTour for stop. Keep single-part questions on Machine_ShowAnswer." +
            "\n10. When asked where a fact came from, search the named subject. Cite the returned source name and section only if the passage supports that claim. If the search finds no support, say so first. You may then explain a general concept, explicitly labeled as general knowledge. If search failed, say lookup was unavailable. Never invent a document or imply that a pump manual covers Unity. Explain what a part does in context using the profile facts instead of reciting its description.";
```
Replacement:
```csharp
        var cfg = _conversationManager != null ? _conversationManager.Config : null;
        var contextBlock = new StringBuilder();
        if (cfg != null)
        {
            contextBlock.Append("\nACTIVE FIELD CONTEXT:");
            if (!string.IsNullOrWhiteSpace(cfg.workerName)) contextBlock.Append($"\n- Worker: {cfg.workerName}");
            if (!string.IsNullOrWhiteSpace(cfg.corporationCode)) contextBlock.Append($"\n- Corporation: {cfg.corporationName} ({cfg.corporationCode})");
            if (!string.IsNullOrWhiteSpace(cfg.factoryCode)) contextBlock.Append($"\n- Factory: {cfg.factoryName} ({cfg.factoryCode})");
            if (!string.IsNullOrWhiteSpace(cfg.defaultTaskType)) contextBlock.Append($"\n- Task Type: {cfg.defaultTaskType}");
        }

        var manifest = _ragBridge != null ? _ragBridge.GetKnowledgeManifest() : null;
        if (manifest != null && manifest.Count > 0)
        {
            contextBlock.Append("\nLOADED KNOWLEDGE BASE MANUALS (AI MEMORY INDEX):");
            int maxEntries = Math.Min(12, manifest.Count);
            for (int m = 0; m < maxEntries; m++)
            {
                var doc = manifest[m];
                string tagPart = !string.IsNullOrWhiteSpace(doc.tags) ? $" [tags: {doc.tags}]" : string.Empty;
                string sumPart = !string.IsNullOrWhiteSpace(doc.summary) ? $" - {doc.summary}" : string.Empty;
                contextBlock.Append($"\n- {doc.sourceName}{tagPart} ({doc.chunkCount} chunks){sumPart}");
            }
        }

        string enhancedInstructions =
            basePrompt.Trim() +
            contextBlock.ToString() +
            "\nCRITICAL RULES:" +
            "\n1. Before answering questions about the machine or its parts, call Machine_GetComponents to read the real component identifiers, descriptions, and assigned status. Ground all machine-specific answers in the returned data." +
            "\n2. Whenever the user asks about a component or asks a follow-up question about a component, ALWAYS call Machine_ShowAnswer using the exact component identifier returned by Machine_GetComponents (e.g., Impeller, PumpCasing, ElectricMotor) and a clear, concise plain-text answer." +
            "\n3. Inspect the Machine_ShowAnswer tool response before speaking: check 'highlighted' and 'uiDisplayed'. Never claim the component was highlighted or the label was shown if the corresponding flag is false; if one failed, explain whether the highlight or the UI label had an issue using 'highlightError' or 'uiError'." +
            "\n4. For a standalone warning, alert, or spatial direction that does not require component highlighting, call Machine_ShowMessage with the matching type and concise text. Include an exact component identifier only when the card should be placed above that component. For component Q&A, always use Machine_ShowAnswer instead." +
            "\n5. Inspect Machine_ShowMessage's 'uiDisplayed' and 'uiError' fields before claiming its card appeared." +
            "\n6. When asked to resize/scale, rotate, or move/translate the machine, call Machine_SetScale, Machine_Rotate, or Machine_Translate immediately." +
            "\n7. Speak briskly, clearly, and concisely in English (1-2 short punchy sentences) with an energetic, natural conversational pace." +
            "\n8. For technical questions, troubleshooting procedures, repair manuals, lubrication specs, or maintenance steps, call search_knowledge_base to retrieve factual domain documentation before answering, and summarize the retrieved facts concisely." +
            "\n9. For show individual parts, a walkthrough, or one by one, call Machine_StartComponentTour once. It handles discovery and display. Check highlighted and uiDisplayed, introduce the first part in your own words and explain that the other cards advance automatically. Use Machine_StopComponentTour for stop. Keep single-part questions on Machine_ShowAnswer." +
            "\n10. When asked where a fact came from, search the named subject. Cite the returned source name and section only if the passage supports that claim. If the search finds no support, say so first. You may then explain a general concept, explicitly labeled as general knowledge. If search failed, say lookup was unavailable. Never invent a document or imply that a pump manual covers Unity. Explain what a part does in context using the profile facts instead of reciting its description." +
            "\n11. LATENCY ROUTING (1-CALL vs 2-CALL): On each user turn, first check whether the loaded Knowledge Base Manuals above or technical specs/SOPs are needed. If RAG is NOT needed (greetings, confirmations, general knowledge, or pure spatial manipulation), respond IMMEDIATELY in a single pass with ZERO search_knowledge_base call. If RAG IS needed, call search_knowledge_base once first and answer after its output returns.";
```

---

### PHASE 6: Package Parity & Memory Maintenance

1. **Mirror `Packages/com.convai.openai/` -> `ConversationalAIOpenSource/com.convai.openai/`**:
   Copy all modified/new `.cs` and `.meta` files from `d:\ThisPC\Documents\ArtureUnity\Arture-AR-6000.4.0f1\Packages\com.convai.openai\` into `d:\ThisPC\Documents\ArtureUnity\ConversationalAIOpenSource\com.convai.openai\`.
2. **Update Agent Memory Files (strictly following anti-staleness boundary rules)**:
   - `Arture-AR-6000.4.0f1/Memory/02-REALTIME-VOICE-AND-AUDIO-PIPELINE.md` & `03-RAG-VECTOR-KNOWLEDGE-ENGINE.md`: document `OpenAIConfig` tenant/worker/serverless sync fields, `ConversationTranscriptUploader`, `RagTenantFilter`, `RagLocalIndex` v2 manifest, `OnKnowledgeManifestReady`, and 1-call vs 2-call AI Memory injection.
   - `ConversationalAIOpenSource/Memory/01-REALTIME-VOICE-AND-AUDIO-PIPELINE.md`, `02-RAG-VECTOR-ENGINE-AND-PROVIDERS.md`, `03-EDITOR-INGESTION-AND-ELEVENLABS.md`: mirror package docs (`ConversationTranscriptUploader`, `RagTenantFilter`, 4-provider filtering, Editor tagging inputs). Do NOT add Unity scene/appsite internals.
   - `arture-appsite/Memory/00-META-OVERVIEW.md`, `01-VOICE-RELAY-AND-REALTIME-PROTOCOL.md`, `03-NEXTJS-DASHBOARD-API-AND-MONGODB.md`: document `arture_corporations`, `arture_factories`, `corporate_owner` role, `POST /api/conversations/ingest`, `GET /api/factories`, `GET /api/technicians/[id]`, `taskType` & `WorkerProfileView`. Do **NOT** reference any C# class/script names inside `arture-appsite/Memory/`.

---

## E. Verification & Acceptance Tests

Run all checks after completing Phases 1–6:

1. **Next.js Typecheck, Lint & Full Integration Test Suite (`arture-appsite`)**:
   ```powershell
   Set-Location d:\ThisPC\Documents\ArtureUnity\arture-appsite
   npm run typecheck
   npm run lint
   npm test
   ```
   Expected: 0 TypeScript errors, 0 ESLint errors, both `tests/water-pump.test.ts` and `tests/multi-tenant-ingest.test.ts` pass completely.

2. **Unity Package Compile Check (`Arture-AR-6000.4.0f1`)**:
   ```powershell
   Set-Location d:\ThisPC\Documents\ArtureUnity\Arture-AR-6000.4.0f1
   dotnet build "./com.convai.openai.csproj" --no-restore -v minimal
   ```
   Expected: `Build succeeded` with `0 Error(s)`.

3. **Sibling Package Parity Check**:
   ```powershell
   $src = Get-ChildItem -Path "d:\ThisPC\Documents\ArtureUnity\Arture-AR-6000.4.0f1\Packages\com.convai.openai" -Recurse -File | ForEach-Object { $_.FullName.Replace("d:\ThisPC\Documents\ArtureUnity\Arture-AR-6000.4.0f1\Packages\com.convai.openai\", "") }
   foreach ($rel in $src) {
     $a = Join-Path "d:\ThisPC\Documents\ArtureUnity\Arture-AR-6000.4.0f1\Packages\com.convai.openai" $rel
     $b = Join-Path "d:\ThisPC\Documents\ArtureUnity\ConversationalAIOpenSource\com.convai.openai" $rel
     if (!(Test-Path $b) -or (Get-FileHash $a).Hash -ne (Get-FileHash $b).Hash) { Write-Host "DIFF: $rel" }
   }
   ```
   Expected: empty output (100% file parity).

4. **Leakage Check (Zero Raw Secrets in Tracked Changes)**:
   ```powershell
   Select-String -Path "d:\ThisPC\Documents\ArtureUnity\arture-appsite\src\**\*.ts*","d:\ThisPC\Documents\ArtureUnity\Arture-AR-6000.4.0f1\Packages\com.convai.openai\**\*.cs" -Pattern "sk-[A-Za-z0-9_-]{20,}|pcsk_[A-Za-z0-9_-]{10,}|mongodb\+srv://[^<\s]+:[^@\s]+@"
   ```
   Expected: empty output.

---

## F. Failure Handling & Edge Cases

- **If `tests/water-pump.test.ts` fails with 403/404**: Check `isPumpDemo` in `src/lib/demo-machine.ts` — verify `admin@arture.demo` and `guest@arture.demo` still resolve `isPumpDemo(user) === true` even without `demoAccount: true` set on the user object.
- **If `dotnet build` fails on `ConvoAIMicPermissionStarter.cs` note**: `com.convai.openai.csproj` compiles the UPM package (`Packages/com.convai.openai/`); `Assembly-CSharp.csproj` compiles `Assets/ConvoAI/`. Check Unity Console or run `dotnet build "./Assembly-CSharp.csproj" --no-restore -v minimal` if `Assembly-CSharp.csproj` exists on disk.
- **If Qdrant / Pinecone returns 400 Bad Request on filtered `QueryAsync`**: Ensure legacy chunks without `corporation_code` are handled either by re-ingesting manuals with the updated `RagKnowledgeBaseWindow` or disabling `filterByTenant` temporarily in `RagConfig` for legacy collections.
- **If `RagLocalCache` loads old v1 `.bin` file after upgrade**: `RagLocalIndex.FileVersion = 2` causes `RagLocalIndex.Load` to return `null` cleanly for v1 files and triggers a fresh filtered sync from remote into a new tenant-fingerprinted `.bin` file.
