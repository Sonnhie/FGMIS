# FGIMS architecture, process flow and business rules

Review date: 16 November 2026  
Application: FGIMS / FGScanner — Finished Goods Inventory Management System  
Review baseline: current working tree, including the pending UI improvements.

## 1. Scope and evidence

This report describes the behavior implemented in the repository. It covers startup, authentication, authorization, inventory receipts, BPPS, shipments, warehouse returns, rack transfers, manual deductions, master data, reports, printing, check-tag snapshots and real-time notifications.

The review traced form event handlers into services, repository methods, entity mappings, utilities and relevant tests. The user manual was read as operating guidance, not as proof that a rule is enforced. Recommendations in this report are proposed changes, not descriptions of current functionality.

No production database was queried, no inventory transaction was posted, and no application code was changed for this analysis. The SQL definitions of the inventory triggers and stored procedures are not included in the reviewed tree. Their internal rules, deployed constraints, scheduled jobs and actual execution behavior therefore remain unverified.

Evidence labels used below:

- **Implemented:** directly visible in executable application code.
- **Dependency:** application code invokes or maps an external database object whose definition was unavailable.
- **Gap:** a missing or inconsistent application rule, or an architectural risk supported by the inspected source. A database constraint may provide additional protection that this review could not verify.

Source references are collected in section 13 and identified as **S01–S30** throughout the report.

Navigation: [Architecture](#2-system-overview) · [Data model](#3-data-architecture-and-stock-identity) · [Permissions](#4-startup-authentication-and-permissions) · [Transaction flows](#5-main-transaction-process-flows) · [Check tags](#8-month-end-inventory-check-tags) · [Findings](#11-prioritized-gaps-and-recommendations) · [Sources](#13-source-reference-index).

## 2. System overview

FGIMS is a Windows desktop application that connects directly to SQL Server. Its central business record is a positive-quantity movement with an `IN` or `OUT` direction. Most posting operations insert `transaction_history` rows. The application expects SQL inventory triggers to maintain `actual_inventory` from those movements.

The system also reads transaction history directly for stock-list calculations, ledger balances and month-end check tags. Consequently, current stock has two application representations: database-maintained inventory balances and balances calculated from movement history. They must reconcile for the same inventory identity and box-count convention.

The optional SignalR server distributes change notifications. It does not receive inventory commands, calculate balances or replace direct database access. Spreadsheet imports and outputs use EPPlus; printed cards, slips and check tags use Windows printing. [S01, S04–S09, S20–S22]

```mermaid
flowchart LR
    Operator[Warehouse staff] --> UI[WinForms screens]
    Files[Excel scan files and DPI plan] --> Excel[ExcelService]
    UI --> Excel
    UI --> Service[TransactionService]
    UI --> Queries[Queries repository]
    Service --> Queries
    Excel --> Queries
    Queries --> EF[InventoryDbContext / EF Core]
    EF --> SQL[(SQL Server)]
    Legacy[TransactionRepo / ADO.NET] --> SQL
    UI --> Legacy
    SQL --> Trigger[Inventory triggers and procedures]
    Trigger --> Balance[actual_inventory]
    UI --> Tags[MonthEndCheckTagService]
    Tags --> EF
    UI --> Print[Print and export services]
    UI --> Client[InventoryRealtimeClient]
    Client <--> Hub[Optional SignalR server]
    Hub --> Other[Other subscribed rack viewers]
```

### 2.1 Layers and responsibilities

| Layer / area | Current responsibility | Architectural observation |
| --- | --- | --- |
| `Program`, login and shells | Startup checks, sign-in, session lifetime, navigation | Main shell chooses accessible menus and constructs modules. |
| `Forms/DataEntry` | File selection, previews, input validation, confirmations, posting | Contains business rules as well as presentation logic. |
| `Forms/Reports`, `Forms/Viewer`, `Forms/Master` | Queries, filters, reports, printing, product maintenance and stock adjustments | Some screens call repositories directly rather than going through a service. |
| `TransactionService` | Product checks, incoming quantity checks, return overflow checks and orchestration | Shipment DPI limits are outside this layer. |
| `Repositories/Queries.cs` | EF queries, stock validation, posting, reversals, ledger and dashboard calculations | A large combined read/write repository carries much of the domain logic. |
| `MonthEndCheckTagService` | Cutoff balances, box evidence, finalized snapshots, revision and tag numbering | Also creates/upgrades its own database tables at runtime. |
| `Util/TransactionRepo.cs` | Older ADO.NET access, product insertion and database number generation | Still used by active paths; not entirely obsolete. |
| `Models`, `Model`, `DTOs` | EF mappings, older models, UI/report payloads and snapshot data | Parallel model families represent overlapping concepts. |
| `UI` | Shared presentation, rack layout, session activity and print-selection guards | Includes cross-cutting behavior as well as styling. |
| SQL Server | Persistent data, expected balance maintenance, numbering procedures and movement classification | Essential behavior depends on database code outside this repository. |
| `FGScanner.RealtimeServer` | Broadcast a warehouse change event | Notification infrastructure only. |

Forms generally construct an `InventoryDbContext`, then `Queries`, then services themselves. `AddCustomServices` registers a few services, but the reviewed startup path does not build/use that container. There is no mandatory central service boundary for all mutations. [S01–S09, S23, S28]

Error handling is also distributed: some methods return success/message tuples, some catch failures and return null/empty/zero, and older data-access methods display message boxes directly. Empty reporting results can consequently mean either no matching records or a caught query failure. A complete central audit/error-logging implementation was not found; `AuditLogsRepo` is a stub. [S04–S05, S23]

### 2.2 Deployment and configuration

- Database configuration is loaded from `C:\FGIMS\dbconfig.env` and environment variables `DB_SERVER`, `DB_NAME`, `DB_USER`, `DB_PASSWORD`. The two active connection helpers differ in how strictly they require the file. Both build a SQL-authentication connection string with `Encrypt=False`.
- `FGIMS_SIGNALR_URL` enables the optional notification connection. The supplied server listens on HTTP port 5055 and maps `/inventoryHub`.
- Startup requires nonempty `packinglist.xlsx`, `TransferSlip.xlsx` and `SF-78-FG003_Rev.00_Stock Card.xlsx` in the deployed `Templates` folder.
- The desktop project retains ClickOnce install/update and signing settings. Tests and server are separate projects. The server and test projects explicitly target .NET 8; the desktop uses the Windows desktop SDK features and includes older framework bootstrapper/reference settings.
- The `Models/Temp` context includes a separate hard-coded connection configuration. No active UI reference to that context was found. Its presence should still be addressed during configuration cleanup; connection values are deliberately not reproduced here. [S01, S20–S23, S28]

## 3. Data architecture and stock identity

### 3.1 Main entities

| Entity / table | Meaning and important fields |
| --- | --- |
| `product` | Part number, part name, customer and master PPS. Part number has a unique index in the EF mapping. |
| `transaction_history` | Movement history: part, production date/version, customer, rack, ERP/storage location, warehouse, quantity, boxes, direction, entry time, remarks, operator, document control number and GUID. |
| `actual_inventory` | Database-maintained stock quantity/boxes plus last movement dates, idle days and movement classification. Mapped as keyless for EF reads. |
| `Shipment_table` | Shipment header keyed by textual `TransactionId`; also has a GUID `ShipmentId`, date, warehouse, customer/market code, status and sync fields. |
| `Return_table` | Return header keyed by textual `TransactionId`; source/destination, date, warehouse, remarks, status and sync fields. |
| `rack_table`, `storage_location` | Rack and storage reference records. Warehouse-specific rack lists are used by receiving forms. |
| `users`, `user_group`, `user_information`, `deparment`, `Modules` | Account and organization data. Current UI permissions use only a subset of these concepts. |
| `inventory_count_batch` | Saved count scope, cutoff, sequence/revision, creator, prefill setting, tag count and `FINALIZED` status. |
| `inventory_count_tag_snapshot` | Saved tag number, dimensions, system totals and serialized quantity-per-box evidence. |
| Clean/rebuild/sync tables | Additional scaffolded mappings exist. A complete active synchronization/rebuild process is not established by these mappings alone. |

The `transaction_history` mapping names `trg_UpdateInventory`. The clean-history mapping names `trg_UpdateInventory_clean`. Current classification calls `sp_UpdateInventoryClassification_clean`. These names prove dependencies, not the contents of those database objects. [S04, S08, S24]

```mermaid
flowchart TD
    Product[Product master: part / customer / PPS] --> Movements[Transaction history]
    Shipment[Shipment header] -->|ControlNumber| Movements
    Return[Return header] -->|ControlNumber| Movements
    Movements -->|Expected SQL trigger| Current[Current inventory]
    Movements --> Ledger[Stock ledger]
    Movements --> StockList[Stock-list balances]
    Current --> StockList
    Movements --> Cutoff[Cutoff balance calculation]
    Product --> Cutoff
    Cutoff --> Batch[Finalized count batch]
    Batch --> Snapshot[Saved tag snapshots]
    Snapshot --> Reprint[Reprint / Excel export]
```

### 3.2 Inventory identity is not uniform across operations

The mapped unique inventory dimensions are:

`Warehouse + Customer + Part number + Production version + Production date + Rack + Storage location`

Application operations use different subsets:

| Operation | Identity actually used |
| --- | --- |
| Shipment/return availability | Part + production date + version + warehouse + rack; quantities are summed over matching rows. Customer and storage location are excluded. |
| Manual deduction | Part + production date + version + warehouse + rack; expects a single matching inventory row. |
| Transfer source validation | Loads rows for part(s) + source rack; selects the first matching part + production date. Warehouse, version and customer are not included in that selection. |
| Stock-list balances | Groups movement history by warehouse, customer, part, version, production date, rack, storage location and PPS category; also requires a positive matching `actual_inventory` row using a narrower identity. |
| Check-tag balance calculation | First nets movements by lot and stock dimensions; final tags merge production dates while retaining part, version, customer, rack, storage location and PPS category. |
| Rack inventory cards | Reads positive current inventory for selected warehouse/rack, then groups by part, PPS category and storage location; lot/version details become card rows. |

These differences matter when two balances share a part/date/rack but differ in warehouse, version, customer or ERP location. See gaps G01 and G04. [S04, S08, S16]

There are narrower preliminary checks too: the Excel shipment/return import uses `CheckIfExist(part, rack, production date)` before later validations. Return import accumulation also omits production version. Later commit-time checks use the stronger shipment/return key, but an earlier incomplete check can still reject or mischaracterize a valid lot. [S04, S09]

### 3.3 Quantities, boxes and PPS

- Piece quantities are integers. Direction is stored separately: `IN` adds and `OUT` subtracts.
- `ProdDate` is the production/lot date. `EntryDate` determines ledger periods and check-tag cutoff balances. A lot date does not backdate its movement.
- Master PPS is the product's pieces-per-box setting. An invalid/nonpositive master PPS falls back to 1 in several posting calculations.
- `BPPS` is an implemented category/remark; the code does not consistently enforce that its quantity is less than master PPS.
- `Exact PPS` means the inspected quantity equals `boxes × product PPS`, unless the explicit remark forces `BPPS`. This arithmetic classification does not prove every physical box has identical contents.
- General displayed PPS can be a rounded average. Check-tag quantity rows deliberately use stricter evidence and can show `Verify` instead. [S04–S09, S15–S16]

For a given identity and cutoff, the intended reconciliation is `pieces = sum(IN pieces) - sum(OUT pieces)` and equivalently for boxes under the agreed box convention. Transfer pairs should net to zero across their two racks; cancellation pairs should net to zero after the reversal's entry date. Applying different box conventions or stock dimensions invalidates that comparison.

| Posting / reading path | Box convention |
| --- | --- |
| BPPS receipt | Stores one box per parsed row. |
| FG incoming receipt | Stores `ceil(quantity / master PPS)` per row. |
| Shipment | Stores one box per parsed row. |
| Warehouse return | Stores `ceil(quantity / master PPS)` per row. |
| Transfer / manual deduction UI | Calculates boxes with ceiling division by master PPS. |
| Stock list, ledger and check-tag history calculations | Treats scan-based FG/BPPS/shipment/return movements as one box per row, otherwise uses stored boxes. |

The stored-versus-reconstructed box distinction is a reconciliation risk, particularly for rows whose quantity exceeds master PPS or for partial-box movements. [S04–S09, S15–S16]

## 4. Startup, authentication and permissions

### 4.1 Startup and sign-in flow

1. Configure WinForms DPI/visual styles and show the splash screen.
2. Load database configuration, open SQL Server and check that `dbo.actual_inventory` exists.
3. Configure spreadsheet support and verify the three required templates.
4. Attempt a real-time connection with a three-second startup timeout. Hub failure permits startup with periodic refresh.
5. Show login; require a user ID and password.
6. Find the account using a case-sensitive user-ID comparison and verify its password.
7. Reject `Inactive`, `Disabled` or `Locked` accounts, an empty role or a nonpositive group ID.
8. Upgrade an accepted legacy plaintext password or outdated bcrypt hash when needed. Update login/activity timestamps only if the password, permissions and enabled state still match the values read.
9. Open `MainForm` and start the inactivity session. Thirty minutes without tracked keyboard/mouse activity signs out; the timer checks every 15 seconds. [S01–S03, S12–S14]

Password hashing uses bcrypt cost 12. Passwords must contain 1–72 UTF-8 bytes and no null character. Unsupported or malformed hash strings cannot fall back to plaintext comparison. No application-level failed-login throttling was found in the reviewed authentication path. [S12–S13]

### 4.2 Authorization actually enforced

| Condition | Current effect |
| --- | --- |
| `UserGroup == 2` | Main shell leaves the operational menus enabled. |
| Other accepted positive group | Disables rack-viewer, warehouse-return report, packing-list report, ledger and data-entry menu groups. Dashboard, stock list, slow-moving list and master list are not disabled by that method. |
| Display name contains the hard-coded privileged name | Stock list adds an Edit Stock action. |
| Display name exactly equals that name | Master list adds a Delete action. |
| Valid `Role` text | Required at login, but not used to authorize individual commands in the reviewed service/repository paths. |

The current privileged-name literal is `N. Marquez`; the containment check and equality check grant different scopes. The authenticated **display name** is passed downstream as `_userid`/operator attribution, rather than the stable database account ID. These are UI permission checks; mutations do not independently re-check the caller's group or role. [S02–S03, S12, S17–S19]

The manual's request to obtain cancellation approval is operating guidance. No approver identity, approval transition or approval record is checked by the cancellation methods. [S04, S26]

## 5. Main transaction process flows

### 5.1 Common import and posting pattern

```mermaid
flowchart TD
    Start[Select warehouse and Excel file] --> Parse[Parse QR and rack rows]
    Parse --> Valid{Applicable validations pass?}
    Valid -->|No| Reject[Show error; do not post accepted batch]
    Valid -->|Yes| Preview[Review in-memory preview and totals]
    Preview --> Confirm{Operator confirms posting?}
    Confirm -->|No| Stop[No stock movement]
    Confirm -->|Yes| Recheck[Service / repository checks]
    Recheck --> Save[Save movement rows and any document header]
    Save --> DB[Database updates inventory]
    DB --> Success[Commit or return success]
    Success --> Notify[Best-effort viewer notification]
    Success --> Output[Enable document output where applicable]
```

The diagram describes the normal path. BPPS can silently omit invalid parsed rows, and classification failure can occur after receipt movements have already saved; these exceptions are detailed below. A file preview is an in-memory staging list, not a persisted draft document. [S05–S11]

### 5.2 Input file and QR conditions

| Input | Layout and behavior |
| --- | --- |
| Scan workbooks | First worksheet; process from row 1; column A = QR value, column B = rack. Rows without either value are skipped. |
| DPI plan | First worksheet; process from row 2; columns = part, quantity, PPS, boxes. Repeated parts are combined for shipment limits. |
| FG QR format | Left side identifies part and final production-version segment; right side encodes `O` + quantity + two-digit day, then month and two-digit year. |
| Example | `PART-A/O10016-11-26` parses as part `PART`, version `A`, quantity 100, production date 16 November 2026. |
| Part formats | FG parsing supports two through five hyphen-separated segments on the left; the last segment is the version. |
| Master data | Parsed part must exist and its customer field must not be null. |
| FG quantity/date | Quantity must be a positive integer; production date uses exact `dd-MM-yy`. |
| Duplicate physical scans | No persisted unique box/QR serial or file-import idempotency key is carried by the active posting payload. Repeating a valid scan can count again. |

`ScannerUtility` has its own parser and tests, but active Excel workflows use parsers inside `ExcelService`; tests of the utility do not by themselves prove the Excel parsers behave identically. [S09, S25]

### 5.3 Incoming finished goods

1. Select warehouse and parse the FG scan file.
2. Build grouped preview totals; no stock is posted during file loading.
3. On confirmation, fetch rack names for that warehouse and validate every accepted row.
4. Validate product existence and strictly positive quantities in `TransactionService.InsertFG`.
5. Insert `IN` history rows with remark `FG`, default ERP/storage location `9151`, a new GUID and operator name. Stored boxes use ceiling division by master PPS.
6. Save rows, then invoke movement classification.
7. On reported success, notify viewers and clear the preview. [S04–S06, S09]

Conditions and limits:

- Rack validation uses `rackName.Contains(importedLocation)`, rather than exact normalized equality. A partial location can therefore pass this form-level test.
- FG parser failure on a populated row rejects the returned batch; rows missing QR or rack are skipped.
- Save and subsequent classification are not enclosed in one explicit outer transaction. A classification error can return failure after history has been committed.
- No persisted receiving document or upload fingerprint prevents a repeat import. [S04, S06, S09]

### 5.4 BPPS incoming

BPPS follows the receiving preview/confirmation flow, but writes `IN`, remark `BPPS`, and `Box = 1` per accepted row. The service checks part existence. [S04–S05, S09]

Important differences from FG incoming:

- BPPS workbook processing adds successful rows and ignores parser failures, then can return overall success. The visible preview may represent only part of the file.
- BPPS parsing splits/indexes/substrings the QR before completing structural checks. Some malformed values throw into the outer file-level catch.
- Quantity is parsed as an integer without an explicit `> 0` check in the BPPS parser/service/repository path.
- It accepts multiple production-date formats; FG parsing uses one exact day-first format.
- Rack substring matching and the receipt/classification transaction boundary are shared with incoming FG. [S04–S05, S09]

### 5.5 Outgoing shipments

1. Load a DPI plan. Aggregate its quantity by trimmed part number using a case-insensitive dictionary.
2. Load the outgoing FG scan file; verify that a stock row exists for each part/date/rack at the preliminary parsing stage.
3. For every parsed row, accumulate two independent limits:
   - **DPI:** cumulative scanned pieces for the part must not exceed that part's plan quantity, across lots and racks.
   - **Stock:** cumulative scanned pieces for part/date/version/warehouse/rack must not exceed available pieces.
4. If any part is missing from DPI, exceeds DPI or exceeds stock, clear the accepted preview. No partially accepted shipment remains available to post.
5. Require warehouse, market/customer code and a nonempty preview; request confirmation and check document-ID reuse.
6. In the repository, begin a serializable transaction and re-query stock. Reject the entire operation if any grouped request exceeds available pieces.
7. Create a shipment header and one `OUT` movement per scan, with remark `FG`, `Box = 1`, document control number and operator.
8. Save, classify movement and commit. Notify viewers; enable packing-list generation. [S04, S07, S09]

Conditions and limits:

- A partial fulfillment below DPI quantity is allowed. Exact equality to the entire DPI plan is not a posting condition.
- DPI limits are held in form memory; the service/repository does not persist the plan or independently enforce it at commit.
- There is no cumulative remaining DPI balance across separate shipment documents.
- Shipment ID format is `SHIPID-yyyyMMdd-sequence`, using `GetNextShipmentId`; the sequence is requested before posting.
- Header `Customer` receives the selected market code; line customer values come from each product. No cross-check proving those values correspond was found.
- Repository availability guards pieces, not a separate available-box limit. [S04, S07, S09, S23]

### 5.6 Warehouse returns / withdrawal to a named destination

1. Select warehouse and load return scan data.
2. Parse QR rows and verify matching stock; the import stage also checks cumulative requested quantity.
3. Review preview; require a destination, remarks and a nonempty accepted batch.
4. Confirm. The form disables upload/file selection during submission and checks return-ID reuse.
5. The service checks master parts and cumulative availability; any overflow rejects all items.
6. The repository revalidates positive input and grouped stock availability inside a serializable transaction.
7. Save a return header and `OUT` history rows, classify movement and commit.
8. Notify viewers, enable the return slip and clear the accepted list. [S04, S05, S09, S10]

Implemented destination choices are `SINA`, `SINB`, `ASSB`, `ASSA`. The header records source `9151` and the selected destination. The movement retains the source warehouse/rack/storage identity; **no matching destination warehouse `IN` is inserted by this operation**. Thus this path is an outbound withdrawal/return record, not a completed warehouse-to-warehouse receipt process. [S04, S10]

Return ID format is `AS-yyyyMMdd-sequence`, using `GetNextReturnId` through the misleadingly named `GetLatestReturnId` wrapper. Stored movement boxes use ceiling division by master PPS; several read models instead treat each return scan as one box. [S04, S10, S23]

### 5.7 Rack/location transfer

1. Choose warehouse, source rack and destination rack; load current source inventory.
2. Select rows and enter transfer quantities. The UI calculates boxes using master PPS.
3. Confirm the selected total quantities/boxes and destination.
4. Repository rejects an empty payload and identical normalized source/destination racks; aggregates requests by part/date/version/customer and verifies master parts.
5. Begin a database transaction, load source stock and compare requested quantities.
6. Insert paired `OUT` at source and `IN` at destination with the same quantity, boxes, lot/version, customer, warehouse and source storage location. Remarks describe the opposite rack.
7. Save, classify and commit; notify viewers and refresh the source preview. [S04, S11]

This is a location move within the selected warehouse. No shipment/return header or persisted transfer control number is created. The two rows use separate GUIDs and descriptive remarks; there is no shared transfer identifier. Source selection omits several stock dimensions and the repository does not explicitly reject nonpositive requested quantities or excessive boxes. [S04, S11]

### 5.8 Manual stock deduction

1. An eligible stock-list user opens Edit Stock for a selected current stock row.
2. The dialog refreshes current stock, takes quantity, calculated boxes and a required reason, and asks for confirmation.
3. The repository requires positive quantity, starts a serializable transaction, locates matching stock and rejects quantity above availability.
4. Insert an `OUT` movement with the reason as remarks, operator, default storage `9151` and no document control number; save and commit.
5. Notify viewers and refresh the dialog/list. [S04, S17, S19]

There is no second approval step, no independent repository permission check and no explicit repository validation that requested boxes are nonnegative or within available boxes. The reason is not automatically prefixed `Manual Deduction`; arbitrary reasons can therefore be categorized as `Other OUT` in the ledger. [S04, S19]

## 6. Cancellation and document lifecycle

Shipment/return cancellation reverses movements; it does not delete the original history rows.

```mermaid
stateDiagram-v2
    [*] --> InMemoryPreview: File loaded
    InMemoryPreview --> Posted: Confirm and commit
    InMemoryPreview --> [*]: Clear or leave screen
    Posted --> Cancelled: Confirm cancellation and commit reversal
    Cancelled --> Cancelled: Repeat cancellation rejected
```

`InMemoryPreview` and `Posted` are explanatory process states. They are not consistently stored as those strings. Posted shipment status is initially empty; return header status can be null. Some movement paths use empty status and others use `Active`. The explicit terminal header value used here is `Cancelled`. [S04, S07, S10]

Cancellation rules:

1. The UI requires Yes/No confirmation with **No** as the default.
2. The repository opens a serializable transaction.
3. A missing document, already-cancelled header or document without history is rejected.
4. For each original history row matching the document control number, insert an opposite direction with copied quantity, boxes and original stock identity.
5. Give each reversal a new GUID, current entry time, current operator and a `Cancelled Shipment` or `Cancelled Return` remark.
6. Set the header status to `Cancelled`; save and commit.
7. Notify viewers. [S04, S27]

Consequences:

- Original document rows remain visible in document queries. Reversal rows omit the original control number, so document totals remain the original gross quantities while the stock ledger includes the reversal.
- Cutoff reports before the reversal date retain the original outbound effect; later cutoffs include the compensating movement.
- No approval record, explicit reason field for cancellation or direct original-row-to-reversal link is created.
- Cancellation does not explicitly call movement classification. Whether the trigger refreshes classification must be verified in SQL.
- Any future cancellation path that reverses an original `IN` would create `OUT`; this generic branch has no additional available-stock check. The present shipment/return posting paths normally create `OUT`. [S04, S16, S27]

## 7. Reporting, inquiry and master maintenance

### 7.1 Stock list

The stock list reconstructs positive balances from history, with PPS categories and scan-box conventions. It also requires a positive matching current-inventory row and uses current inventory for movement metadata. This is a hybrid read model, not a simple display of `actual_inventory`.

Filters include part/customer/rack/version substring matches, exact warehouse/PPS/movement choices and inclusive production-date boundaries. Results are paged. Displayed general PPS is master PPS for Exact PPS, otherwise quantity divided by boxes, rounded to two decimals. This average is not used as proof of box contents for check tags. [S04, S15, S17]

### 7.2 Ledger

- Requires part, production version and warehouse; an inverted date range returns no ledger.
- Beginning pieces/boxes are net movements before the selected start date.
- The period includes the entire end date by comparing against the next day's midnight.
- Detailed mode retains individual movements; summary mode groups by day, category and operator.
- Running pieces/boxes add IN and subtract OUT in timestamp/ID order.
- Categories are inferred from remarks and control-number prefixes: transfer, cancellation, stock adjustment, shipment, warehouse return, BPPS, finished goods, other IN/OUT.
- History is not removed simply because a header is cancelled; compensating movements carry the inventory correction. [S04, S15, S18]

### 7.3 Dashboard and slow-moving stock

Monthly stock uses prior-year net history plus monthly IN/OUT movements. Customer stock uses current inventory. Shipment/return metrics select history using document prefixes and sum original outbound quantities, so they represent gross document movements rather than net quantities after cancellation.

Slow-moving views use classification `SLOW`; the dashboard count counts distinct positive-stock parts. The main slow-moving list selects classified rows without the same explicit positive-quantity filter. Current movement-aging thresholds cannot be established without the classification procedure. An older utility contains classification SQL, but it is not the definition of the procedure used by current posting paths. [S04, S23, S29]

### 7.4 Rack viewers and inventory cards

- Ecozone viewer uses `WH1`; Main Warehouse viewer uses `WH2`. Rack grid configurations are hard-coded in the viewer classes.
- Queries read current inventory by warehouse/rack; part search shows matching locations and selection highlights details.
- A semaphore serializes database work within each viewer. Notifications trigger refresh; a two-minute timer provides fallback refresh and reconnect attempts.
- Inventory-card printing requires a selected rack and prevents concurrent previews. A selection-version guard rejects a load whose selected rack changed while the query was running.
- Each preview owns its loaded card list until closed. Cards are current-stock outputs, not saved month-end snapshots.
- Cards group current stock by part/category/storage location, with lot rows. Non-exact card rows still use integer `quantity / boxes` for displayed per-box quantity while preserving the actual calculated total. This differs from check-tag `Verify` behavior. [S04, S20, S30]

The shell holds a single static `Viewer` instance. Requesting a different warehouse while that instance is open returns the existing viewer without changing its warehouse; close/reopen is currently needed to guarantee a different view. [S03]

### 7.5 Product master

Product creation collects part, name, customer and integer PPS and inserts through legacy ADO.NET. The form uses `int.Parse` before its insertion try/catch, and the path lacks comprehensive required-field/PPS validation. Database uniqueness can reject a repeated part, but the form does not establish all conditions before attempting insertion.

Product deletion removes the selected entity by ID. The reviewed deletion path has no application rule preventing removal of a part referenced by historical or current stock; deployed foreign keys may still restrict it. Product values are consulted by later classification and output, so master changes can affect newly calculated reports. [S04, S19, S23]

## 8. Month-end inventory check tags

### 8.1 Scope and cutoff rules

1. Default cutoff is the last day of the previous month. The reviewed service accepts any cutoff date; it does not require a calendar month-end or enforce a closed accounting period.
2. Include positive-quantity `IN`/`OUT` history for the selected warehouse with `EntryDate < midnight after cutoff`.
3. Net movements by stock/lot identity; omit nonpositive lot balances.
4. Build tags from remaining balances, merging lot dates into tag-level part/version/customer/rack/storage/PPS groups.
5. Offer all racks, an exact selected rack, or an inclusive numeric rack range.
6. A range such as `R1-01` to `R1-10` requires the same prefix and consistent suffix format, rejects reversed endpoints, includes both endpoints and excludes separately formatted names such as `R1-010`.
7. The optional part-number filter is a print/export subset; it does not create an independently numbered batch scope. Saved history can also be filtered for printing. [S08, S16, S21]

### 8.2 Snapshot and revision lifecycle

```mermaid
flowchart TD
    Scope[Choose cutoff, warehouse and rack scope] --> Existing{Finalized batch exists?}
    Existing -->|No| Calculate[Calculate historical balances]
    Existing -->|Yes: reprint| Load[Load saved snapshot]
    Existing -->|No: new revision| Calculate
    Existing -->|Cancel| Stop[No generation]
    Calculate --> Persist[Save finalized batch and tag details]
    Persist --> Filter[Apply print filters]
    Load --> Filter
    Filter --> Preview[Preview / print / Excel]
```

- Batches use modes `ALL`, `RACK`, `RANGE`; scope, cutoff and warehouse determine which prior revision is offered.
- An existing batch prompts Yes = reprint saved data, No = capture a new revision, Cancel = stop.
- Batch format: `CT-yyyyMMdd-WHn-B###-R##`. Revision increments within exact scope; batch sequence increments within warehouse/cutoff.
- Saved tag numbers use cutoff `yyMM`, the final warehouse character and a monthly sequence formatted to at least four digits. Unique indexes protect tag numbers and batch sequences.
- Finalized snapshots preserve system totals, identifiers, material labels and quantity rows for reprints. Later history changes do not rewrite the existing snapshot.
- The latest-history list returns at most 500 finalized batches.
- The service creates missing snapshot tables and adds the quantity-details column at runtime. It is not a complete migration framework.
- Balance generation happens **before** the explicit serializable transaction that assigns/persists batch identifiers; it is not a guaranteed single-transaction capture of all source reads. [S08, S16, S24]

### 8.3 Whole-number quantity evidence and `Verify`

Known individual-box movements are grouped by recorded box quantity. Matching OUT movements remove corresponding quantities from that multiset. Bulk movements or an unmatched negative quantity group do not establish the exact contents of remaining boxes; those balances are represented as missing details.

`CheckTagQuantityUtility.GetRows` verifies that detail quantities and boxes add up to the saved system totals and that each known row satisfies `quantity per box × boxes = total`. Invalid/missing details fall back to `Verify`, preserving the piece and box totals. A divisible aggregate average alone is not sufficient evidence.

Example: 12,600 pieces in 19 boxes must not be changed to 19 × 663 = 12,597. If the records cannot establish all box contents, the tag keeps 19 boxes and 12,600 pieces and marks per-box quantity `Verify`. Mixed known boxes, such as 80 and 120 pieces, retain those separate whole-number rows. [S08, S15–S16, S25]

### 8.4 Printing and Excel outputs

- Prefill unchecked gives blind-count printing; quantity detail rows are populated only when prefill is enabled.
- Six panels print per A4 page. Each panel allows four quantity rows; longer box lists continue on additional panels under the same tag.
- Missing quantities print `Verify` and a count-each-box note. Continuation panels identify their continuation sequence and the tag totals.
- Material code currently equals part number; unit defaults to `PC`, class to 1. Printed Description is hard-coded `Ecozone`, even though the UI permits `WH2`.
- The Excel exporter includes system totals, blank Physical Count, a variance formula and remarks. It exports the current filtered saved-tag list.
- There is no reviewed workflow to submit counted quantities back into the database, approve variances, reconcile stock or close/lock a counting period. `FINALIZED` means the report snapshot is saved; it is not approval of a physical count.
- Current Excel implementation creates `Inventory Count Tags` only. An existing test expects `Box Quantity Details`; that mismatch remains unresolved. [S09, S16, S21–S22, S25]

## 9. Transaction boundaries and concurrency

| Operation | Application transaction | Additional conditions |
| --- | --- | --- |
| FG / BPPS incoming | `SaveChanges`, then classification; no explicit outer transaction | History save can succeed before a later classification failure is reported. |
| Shipment | Explicit serializable | Re-reads grouped stock, saves header/lines, classifies, commits. |
| Warehouse return | Explicit serializable | Re-reads grouped stock, saves header/lines, classifies, commits. |
| Rack transfer | Explicit transaction with default provider isolation | Validation is against an incomplete stock identity. |
| Manual deduction | Explicit serializable | Re-reads quantity; does not explicitly classify afterward. |
| Shipment / return cancellation | Explicit serializable | Checks header state, inserts reversals and changes status atomically; no explicit classification call. |
| Check-tag snapshot | Explicit serializable for persistence/numbering on relational providers | Source balance generation precedes that transaction. |

Serializable isolation is meaningful protection around the repository availability checks; it is not a substitute for validating the correct identity or defining the SQL trigger behavior. No retry policy for deadlocks or number-generation races was found in these paths. [S04, S08]

No universal idempotency key protects repeat uploads. Shipment/return textual document keys and their duplicate checks provide document-level protection; newly generated transaction GUIDs alone do not detect replayed physical scans. [S04–S11]

## 10. Cross-cutting business conditions

| Rule | Current implementation |
| --- | --- |
| Positive movement quantity | Enforced for FG import/service, outgoing/returns repository and manual deduction; inconsistent for BPPS and transfer. |
| No overselling / over-withdrawal | Rechecked at commit for shipment, return and manual deduction; transfer check uses incomplete dimensions. |
| Valid destination rack | Receiving checks selected warehouse rack list using substring matching; transfer relies heavily on UI selection. |
| Full-file acceptance | Shipment rejects any flagged row; FG import rejects malformed populated rows; BPPS can silently accept a subset; blank/incomplete workbook rows can be skipped. |
| DPI cap | Part-based in the shipment form; allows under-fulfillment and is not a persisted cross-document commitment. |
| FIFO / FEFO | No automatic allocation or oldest-lot enforcement found; operators supply/select production lots. |
| Production-date policy | Parsing validates date syntax; no general future-lot restriction was found. |
| Accounting close / backdating | Entry time is normally `DateTime.Now`; no period-lock rule was found. Check-tag cutoffs are historical reads. |
| Physical box identity | No unique physical box identity is persisted in the scanned payload; history can establish quantity patterns without uniquely identifying physical boxes. |
| Cancellation approval | Operator confirmation only; manual approval guidance is not modeled/enforced. |
| Negative/zero balances | Most stock outputs omit nonpositive quantities; output filtering is not a database invariant preventing them. |
| Real-time reliability | Best-effort notification after successful mutations; hub failure does not undo committed stock. |
| Data synchronization | `IsSynced`/`SyncStatus` fields are written, but no complete active sync worker is demonstrated. SignalR events do not synchronize stock rows. |
| Audit attribution | Movement operator is a display-name string; no mandatory central audit-command/approval log was found. `AuditLogsRepo` is a stub. |

## 11. Prioritized gaps and recommendations

Priority indicates recommended order of investigation, not proof of a production incident. Database-dependent effects require validation against deployed SQL.

| ID / priority | Finding and consequence | Recommended change | Evidence |
| --- | --- | --- | --- |
| G01 — High | Transfer validation can choose stock from a different warehouse/version/customer because the source lookup only matches part/date after loading by rack. Nonpositive transfer quantities are not explicitly rejected. | Use one complete stock key, aggregate requests per key, validate positive pieces and appropriate boxes, and re-read under a suitable transaction. | S04, S11 |
| G02 — High | BPPS can silently skip bad records; malformed QR indexing occurs before guards; positive quantity is not consistently enforced. Staff may post an incomplete file or invalid movement. | Use one guarded parser, return row-level errors, enforce positive quantities at the repository boundary and explicitly choose all-or-nothing import behavior. | S04–S05, S09 |
| G03 — High | FG/BPPS history can commit before classification fails, returning an error that can encourage a duplicate retry. | Define one atomic receipt boundary or report classification as a separate recoverable result; add receipt/import idempotency. | S04–S06 |
| G04 — High | Stock identity and box conventions differ between writes, current balances, cards, ledger and tags. Customer/storage dimensions can be merged during availability checks. | Establish a canonical stock key and one documented box policy; reconcile SQL balances and each read model with mixed/full/partial-box examples. | S04, S08, S15–S17 |
| G05 — High | Permissions depend on menus and a hard-coded display name; mutation methods do not check authorization. Approval guidance is not implemented. | Use stable account IDs and explicit capabilities at a common command boundary; model approval if required by operations. | S02, S12, S17–S19, S26 |
| G06 — High | Essential triggers, sequence procedures and classification definitions are absent. Source-only review cannot prove stock maintenance, aging thresholds or concurrency behavior. | Version database DDL and procedures; add SQL Server integration tests for posting, reversal, reconciliation and concurrent deductions. | S04, S08, S23–S24 |
| G07 — Medium | Shipment DPI validation is in form memory and can become stale or be bypassed by another caller; separate documents do not consume a shared plan balance. | Persist plan identity and enforce the intended cap at commit. Confirm whether the business cap is per shipment, per plan or cumulative. | S04, S07, S09 |
| G08 — Medium | Receipt rack validation uses substring matching. Partial rack text can pass a master-rack check. | Match exact trimmed/normalized warehouse/rack keys at the domain boundary. | S05–S06 |
| G09 — Medium | Cancellation reversals have no explicit source-document/row link; report totals remain gross and classification is not explicitly refreshed. | Link reversals to source movements, define gross versus net reporting and verify classification refresh behavior. | S04, S27, S29 |
| G10 — Medium | Manual deduction defaults storage to `9151`, uses an incomplete identity and validates pieces without a box-policy check. Arbitrary reasons can evade Stock Adjustment categorization. | Carry the selected full identity, use a structured adjustment type/reason and validate both quantities under the chosen box policy. | S04, S17, S19 |
| G11 — Medium | Snapshot balances are read before the snapshot persistence transaction. A new revision can mix source/master changes across reads. | Capture all source reads under an appropriate consistent-read boundary and keep saved metadata explicit. | S08 |
| G12 — Medium | Dashboard prior-month shipment/return quantity variables stay at zero; displayed “vs prev” changes are not calculated against the preceding month. Cancelled documents are included in gross prefix totals. | Advance the prior-month value and label/reconcile gross/net metrics explicitly. | S04, S29 |
| G13 — Medium | Non-exact inventory cards display integer average quantity per box, although actual total is preserved. That average may not describe any real box. | Apply the evidence/Verify approach to cards or clearly label the value as an average, subject to operating requirements. | S04, S15, S30 |
| G14 — Medium | Check-tag print/Excel Description is fixed to Ecozone while WH2 is selectable; the Excel detail-sheet expectation differs from implementation. | Derive location labels from warehouse data and resolve the workbook contract with its existing test. | S16, S21–S22, S25 |
| G15 — Medium | Product creation has weak validation and deletion lacks an explicit stock/history-use rule. | Validate required fields and positive PPS; prefer controlled deactivation or enforce referenced-master deletion rules. | S04, S19, S23 |
| G16 — Medium | SQL connections disable encryption; the supplied hub has HTTP/no authentication or authorization configuration. | Establish the deployment trust boundary, transport protection and hub access rules appropriate to the network. Keep real-time events separate from authority to post stock. | S12, S20, S23 |
| G17 — Low | A single viewer instance retains the warehouse selected when opened. A later request for the other warehouse can show the previous warehouse. | Use one viewer per warehouse or explicitly switch/reload the existing instance and title. | S03 |
| G18 — Maintainability | Parallel contexts/models, direct repository calls from forms, string-based categories/statuses and unused DI registration make rules easy to diverge. | Consolidate the active domain, command boundary, connection configuration and typed workflow states incrementally, preserving existing document behavior. | S02–S09, S23–S24, S28 |

### 11.1 Suggested implementation order

1. Obtain/version the deployed SQL objects and establish stock reconciliation examples before changing balance rules.
2. Correct transfer identity/quantity checks, BPPS validation and receipt atomicity/idempotency.
3. Standardize stock identity and box semantics across database maintenance, reads and printed outputs.
4. Replace display-name permissions and define whether approval is a real required state.
5. Persist/enforce shipment-plan rules if the business requires caps beyond one preview.
6. Improve reversal links, dashboard metrics, master-data lifecycle and count-snapshot consistency.
7. Consolidate legacy data access and add SQL Server integration coverage.

## 12. Verification limits and business decisions still needed

The repository contains focused tests for transaction service checks, report grouping/date ranges, password handling, QR utilities, PPS rules, inventory-card selection, rack-range matching, box-detail reconciliation and check-tag snapshot/reprint behavior. Several repository tests use EF's in-memory provider and ignore its transaction warning; they do not execute SQL triggers or establish actual SQL Server locking behavior. [S25]

No tests were rerun for this documentation-only task. The preceding UI verification in this chat reported 177/178 full-suite tests passing, with the existing missing Excel detail-sheet expectation as the single failure. That result is historical verification context, not a new test run for this report.

The following points require business-owner or database evidence before a definitive domain specification can be written:

- What BPPS means operationally, and whether its quantity must be below master PPS or can represent any nonstandard pack.
- Whether one scan always represents exactly one physical box, and how partial-box deductions/transfers affect remaining boxes.
- Whether storage location/customer are independently stock-separating dimensions for every operation.
- Whether warehouse returns are complete withdrawals or must later generate a linked destination receipt.
- Whether DPI is a per-document limit or a persistent fulfillment plan, and whether under-fulfillment is allowed.
- Which roles may post, adjust, cancel, modify masters and generate/revise count batches, and which actions require another approver.
- The authoritative slow/nonmoving thresholds and the purpose of clean-history/classification objects.
- The approved rules for closed periods, backdated corrections, stock-count variance approval and reconciliation.
- Whether document/dashboard quantities should be gross, net of cancellation, or show both.
- How deployed trigger constraints, actual table relationships and SQL permissions differ from the scaffolded mappings.

## 13. Source reference index

References point to repository files; method names identify the inspected implementation when line numbers change.

| ID | Source and relevant area |
| --- | --- |
| S01 | [Program.cs](Program.cs) — `Main`, `LoadResources`, `DatabaseTest`, `CheckApplicationFiles`. |
| S02 | [MainForm.cs](MainForm.cs) — `AccessControlFeatures`, navigation and module construction. |
| S03 | [login.cs](login.cs), [Viewer.cs](Viewer.cs) — session startup/logout and `Viewer.GetInstance`. |
| S04 | [Repositories/Queries.cs](Repositories/Queries.cs) — transfer, receipt, shipment, return, cancellation, deduction, inventory, ledger and dashboard queries. |
| S05 | [Services/TransactionService.cs](Services/TransactionService.cs), [BPPS.cs](Forms/DataEntry/BPPS.cs) — service validation and BPPS posting UI. |
| S06 | [Incoming.cs](Forms/DataEntry/Incoming.cs) — rack checks, confirmation and receipt posting. |
| S07 | [Shipments.cs](Forms/DataEntry/Shipments.cs) — `ReferenceData`, file validation, DPI/stock totals and submission. |
| S08 | [MonthEndCheckTagService.cs](Services/MonthEndCheckTagService.cs) — schema initialization, `GenerateAsync`, snapshots, numbering and history. |
| S09 | [ExcelService.cs](Services/ExcelService.cs) — active QR parsers, upload readers, DPI plan and report/template output. |
| S10 | [WarehouseReturn.cs](Forms/DataEntry/WarehouseReturn.cs), [designer](Forms/DataEntry/WarehouseReturn.Designer.cs) — submission and destination choices. |
| S11 | [ChangeLocations.cs](Forms/DataEntry/ChangeLocations.cs) — selected quantities and paired-rack transfer submission. |
| S12 | [UserService.cs](Util/UserService.cs) — authentication, account checks and compare-and-update login activity. |
| S13 | [PasswordHasher.cs](Util/PasswordHasher.cs) — supported password/hash rules and legacy upgrades. |
| S14 | [SessionManager.cs](UI/SessionManager.cs) — activity tracking and timeout. |
| S15 | [InventoryPpsUtility.cs](Util/InventoryPpsUtility.cs), [CheckTagQuantityUtility.cs](Util/CheckTagQuantityUtility.cs) — PPS classification, averages and box-evidence checks. |
| S16 | [MonthEndCheckTagForm.cs](Forms/Reports/MonthEndCheckTagForm.cs), [MonthEndCheckTagHistoryForm.cs](Forms/Reports/MonthEndCheckTagHistoryForm.cs), [CheckTagPrintService.cs](Services/CheckTagPrintService.cs) — user scope, revisions/reprints, prefill and panels. |
| S17 | [InventoryControl.cs](Forms/Reports/InventoryControl.cs) — stock filters, adjustment access and check-tag entry point. |
| S18 | [Ledger.cs](Forms/Reports/Ledger.cs) — detailed/summary selection and stock-card export. |
| S19 | [StockEdit.cs](Forms/DataEntry/StockEdit.cs), [MasterList.cs](Forms/Master/MasterList.cs), [ProductMasterlist.cs](Forms/Master/ProductMasterlist.cs) — adjustment and master maintenance. |
| S20 | [InventoryRealtimeClient.cs](Services/InventoryRealtimeClient.cs), [server Program.cs](FGScanner.RealtimeServer/Program.cs), [InventoryHub.cs](FGScanner.RealtimeServer/InventoryHub.cs) — optional notification infrastructure. |
| S21 | [RackLocationRange.cs](Util/RackLocationRange.cs), [InventoryCheckTagData.cs](DTOs/InventoryCheckTagData.cs) — range matching and tag defaults. |
| S22 | [InventoryCheckTagExcelService.cs](Services/InventoryCheckTagExcelService.cs), [PrintService.cs](Services/PrintService.cs) — export and printed output services. |
| S23 | [TransactionRepo.cs](Util/TransactionRepo.cs), [Database connection helper](Database/db_connection.cs), [legacy connection helper](Util/db_connection.cs), [AuditLogsRepo.cs](Util/AuditLogsRepo.cs) — ADO.NET, numbering, configuration and audit stub. |
| S24 | [InventoryDbContext.cs](Models/InventoryDbContext.cs), [ActualInventory.cs](Models/ActualInventory.cs), [TransactionHistory.cs](Models/TransactionHistory.cs), [ShipmentTable.cs](Models/ShipmentTable.cs), [ReturnTable.cs](Models/ReturnTable.cs), [count batch](Models/InventoryCountBatch.cs), [tag snapshot](Models/InventoryCountTagSnapshot.cs) — entity definitions, keys, trigger mappings and relationships. |
| S25 | [FGScanner.Tests](FGScanner.Tests) — transaction, QR/PPS, inventory-card, rack-range, snapshot, quantity and Excel contract tests. |
| S26 | [USER_MANUAL.md](USER_MANUAL.md) — operating guidance, including approval wording. |
| S27 | [ShipmentReport.cs](Forms/Reports/ShipmentReport.cs), [ReturnListControl.cs](Forms/Reports/ReturnListControl.cs) — document output and cancellation UI. |
| S28 | [ServiceCollectionExtensions.cs](Services/ServiceCollectionExtensions.cs), [legacy Dbcontext](Database/Dbcontext.cs), [legacy models](Models/Models.cs), [temporary context](Models/Temp/InventoryDbContext.cs), [desktop project](FGScanner.csproj), [server project](FGScanner.RealtimeServer/FGScanner.RealtimeServer.csproj), [test project](FGScanner.Tests/FGScanner.Tests.csproj) — composition, parallel models and build/deployment settings. |
| S29 | [Dashboard.cs](Forms/Reports/Dashboard.cs), [SlowMovingControl.cs](Forms/Reports/SlowMovingControl.cs) — inquiry screens; query calculations are in S04. |
| S30 | [MainWarehouseViewer.cs](Forms/Viewer/MainWarehouseViewer.cs), [EcozoneMainViewer.cs](Forms/Viewer/EcozoneMainViewer.cs), [RackPrintSession.cs](UI/RackPrintSession.cs) — warehouse mapping, refresh and preview ownership. |
