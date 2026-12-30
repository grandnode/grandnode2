# Staff audit trail

What GrandNode records about the work of its staff, how long it keeps it, and who can read it. The trail is meant for
the evidence a SOC 2 or ISO 27001 audit asks for: who changed what, when, from where, and who signed in.

## What is recorded

The trail records the requests of staff: the Admin, Store and Vendor panels, the Web API, SCIM provisioning, and the
storefront while a staff member impersonates a customer. Changes a customer makes on the storefront are not recorded.

| Kind | Recorded when |
|---|---|
| Insert, Update, Delete | a staff request writes a record. An insert lists the fields that were set, an update the fields that changed with their old and new values. A delete records only the type, id and name of the record: its field values are not kept. Deleting a customer is recorded as an update, see below. |
| Bulk | a request updates or deletes many records with one filter. The entry holds the operation and the filter, not every record. |
| SignIn, SignInFailed, SignOut | an administrator, store manager, vendor or sales manager signs in, fails to sign in or signs out, through any login page or the OpenID Connect sign-in. Controlled by `LogStaffSignIns`. |
| AccessDenied | a staff member with access to the Admin panel is refused a page or action for lack of a permission. A refusal of anyone else, such as a store manager or a vendor in their own panel, is not recorded: they are sent to the login page. |
| Export | a staff member exports data as a file (orders, customers, products and the other lists with an export). The CSV file with the recipients of a product batch is not recorded, although it holds customer e-mails. |
| ImpersonationStart, ImpersonationEnd | a staff member starts or ends impersonating a customer. |
| Plugin | a plugin is installed, uninstalled, removed or uploaded. |
| AuditLogViewed, AuditLogExported | someone opens or exports the audit log itself. |

Each entry holds the staff member (id and e-mail at that time), the impersonated customer, the staff store and
vendor, the IP address and user agent, the source (Admin, Store, Vendor, Api, Scim, Storefront), the action as
*Area / Controller / Action*, and the record with its type, id, name and store. One operation id is shared by every
entry of one request or import, so the entries of one save can be read together.

**Deleted customers.** A deleted customer keeps its record with the personal data cleared, so the deletion by staff is
an Update entry, and its old values are the erased data: e-mail, name, addresses and the other cleared fields.
Entries of earlier edits keep their values too. They stay until the retention period ends, see
[Deleting a customer](privacy.md#deleting-a-customer).

What is left out on purpose:

* **Secrets.** A field whose name contains `password`, `salt`, `hash`, `secret`, `apikey` or `api_key`, `token` or
  `privatekey` (case ignored) is listed as changed, with its values masked. Binary fields are not compared: a written binary field is listed as
  changed, without its content.
* **Bookkeeping.** Fields named `CreatedOnUtc`, `UpdatedOnUtc`, `CreatedBy`, `UpdatedBy`, `Ticks`,
  `LastActivityDateUtc`, `LastIpAddress` and `LastVisitedPage` are not compared, on every entity type (a plugin's
  own entities included).
* **Long values** are cut to 1024 characters, and the change is marked as truncated.
* Queued e-mails and the audit entries themselves are not audited.

## Configuration

Section `Audit` of `appsettings.json`. It is set in the configuration and not in the admin panel, so a staff member
cannot shorten what the trail keeps or switch the sign-in log off. Keep the values the same on every instance.

| Key | Default | Meaning |
|---|---|---|
| `RetentionDays` | `365` | Days an entry is kept. The **Audit log retention** task deletes older entries once a day. `0` keeps entries forever. Audits usually expect at least 365. |
| `LogStaffSignIns` | `true` | Records staff sign-ins, failed sign-ins and sign-outs. |

The **Audit log retention** task is on after installation. Changes are recorded whatever these settings say;
only the sign-in events can be switched off.

## Reading the trail

* **System → Audit log** in the Admin panel lists the entries, filtered by date, text, source, kind, entity type,
  entity id, store and operation id. An entry opens with its changed fields.
* **Change history** on the edit page of a record shows the history of that record.
* **Export** writes the filtered entries as CSV, one row per changed field. A cell that starts with `=`, `+`, `-` or
  `@` gets a leading quote, so a spreadsheet never runs it as a formula.

Access needs the **Manage Audit Log** permission (list, preview, export). After installation only the Administrators
group has it. Opening and exporting the log are recorded in the log as well.

## Forwarding entries

Every stored entry publishes an `AuditEntryCreated` notification (`Grand.Infrastructure.Audit`). A plugin can handle
it to send the entry to a SIEM or another store that staff cannot change. GrandNode itself ships no forwarder.
