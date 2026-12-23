# Privacy and consumer rules

What GrandNode does for the privacy and consumer protection rules that apply to online shops in the EU, and what
a store owner still has to do. The rules covered here are the GDPR (Regulation (EU) 2016/679), the right of
withdrawal (Directive 2011/83/EU, art. 11a added by Directive 2023/2673), the prior price of a reduction (Directive
98/6/EC, art. 6a) and product safety information (Regulation (EU) 2023/988, art. 19).

The obligations fall on the store, not on the software it runs on. GrandNode provides the functions; whether a store
meets the rules depends on how it is configured, on its content and on the plugins it adds. This page is not legal
advice.

Several of these functions are off after installation, or keep a value an existing installation already had. Check
each setting below on your store.

## Personal data retention

The **Personal data retention** task deletes personal data once it is older than its retention period. Configure
the periods in the `DataRetention` section of `appsettings.json`. A period of `0` keeps the data forever.

| Key | Default | Deletes |
|---|---|---|
| `QueuedEmailDays` | `90` | Queued e-mails that were sent, or that used all their tries (body, addresses, links). E-mails still waiting to be sent are never deleted. |
| `ContactUsDays` | `365` | Contact form messages (name, e-mail, IP address, enquiry) and the files uploaded with them. |

**The task is off after installation and after the upgrade that adds it.** Turn it on in **System → Schedule
tasks**. It runs once a day.

Data not listed here is not deleted by age. Orders, merchandise returns, payment transactions and reviews are kept,
because tax and accounting rules usually require them. The staff audit trail has its own retention period
(`Audit:RetentionDays`). Guest accounts are deleted by the **Delete guests** task.

## Deleting a customer

Deleting a customer, whether by the customer in their account, in the admin panel, through the API or as a
sub-account, erases the personal data of the account:

* the e-mail and username are replaced, and the password, admin comment, last IP address, last visited page,
  coordinates, custom attributes, addresses, user fields, cart, customer groups and tags are cleared;
* the customer's notes, password history, contact form messages and external sign-in links are deleted;
* the newsletter subscriptions of the account and of its former e-mail are removed in every store;
* the queued e-mails sent to the former e-mail, and the invoice e-mails of the customer's orders, are deleted.

A subscription or queued e-mail stays while another account still has the same e-mail address. The customer record
itself stays, so its orders, merchandise returns, payment transactions and reviews keep their reference.

Personal data stays outside the account after the deletion:

* **Orders** keep the customer's e-mail, name and addresses, because tax and accounting rules usually require them.
* **Payment transactions** keep the customer's e-mail.
* **Merchandise returns** keep the pickup address, and the return of a [withdrawal](#withdrawal-from-the-contract)
  also the name and e-mail of the person who declared it, in its comments. The order note of a cancelled order keeps
  the same two.
* **Documents** assigned to the customer keep the e-mail they were assigned to.
* **Gift vouchers** keep the names and e-mails of the sender and the recipient.
* **Queued e-mails sent to another address**, for example the e-mail of a billing address, stay, except for the
  invoice e-mails.
* **The staff audit trail.** When staff delete the customer, in the panel or through the API, the audit entry keeps
  the old values of the cleared fields: e-mail, name, addresses. Entries of earlier staff edits keep theirs too. They
  are deleted after `Audit:RetentionDays` (365 by default, `0` keeps them forever), see
  [Staff audit trail](audit-trail.md).
* **The campaign history.** Every newsletter campaign sent to the customer keeps a record with the e-mail address. It
  has no retention period, and the admin panel only displays it.

Take them into account when you answer an erasure request and when you write your privacy policy.

## Settings to check

| Setting | Where | After installation | What it does |
|---|---|---|---|
| Allow users to delete account | Settings → Customer | off | The customer can delete the account from *My account*. |
| Allow users to export account | Settings → Customer | off | The customer can download their account, addresses and orders as an Excel file. |
| 'Accept privacy policy' enabled | Settings → Customer | off | The registration form asks the visitor to accept the privacy policy. |
| Newsletter ticked by default | Settings → Customer | off | The newsletter box on the registration form starts ticked. Keep it off: consent to marketing e-mails must be an unticked box. |
| Display cookie information | Settings → General | off | Shows the cookie banner. |
| Display Privacy Preference | Settings → General | off | Lets visitors turn each optional cookie on or off. |
| Offer the withdrawal from the contract | Settings → Sales, merchandise return tab | on | The withdrawal function described below. |
| Number of days that the merchandise return is available | Settings → Sales, merchandise return tab | 365 | Also limits the withdrawal of a delivered order. `0` means no limit. Never set it below the legal withdrawal period. |
| Days to return counted from | Settings → Sales, merchandise return tab | delivery | The day the period above starts. Keep it on the delivery: the legal period starts then, not when the order is placed. |

An existing installation keeps the values it had before an upgrade. In particular, the withdrawal function is **off**
on a store upgraded from a version without it, *Newsletter ticked by default* keeps its old value, and *Days to return
counted from* is the **order date** on a store upgraded from a version without that setting.

## Newsletter

A subscription made on the registration form, on the account info page or in the newsletter block is stored
inactive, and the subscriber gets an activation e-mail. The subscription becomes active only after the subscriber
follows its link. Unticking the box on the account info page unsubscribes at once.

## Cookies and analytics

The Google Analytics and Facebook Pixel plugins render their scripts only with the visitor's consent:

1. the visitor's choice in the cookie banner or in privacy preferences decides;
2. without a choice, a browser that sends the Global Privacy Control signal (`Sec-GPC: 1`) gets no tracker;
3. otherwise the plugin's *consent default state* applies. It is off by default, so the trackers are opt-in.

To collect consent, turn on *Display cookie information* and *Display Privacy Preference*. Other plugins, chat
widgets and scripts you add through themes or widget zones are outside these rules. Check that they wait for consent
too.

## Withdrawal from the contract

With *Offer the withdrawal from the contract* on, the footer of the default, Modern and Nordic themes and the order
details page show a **Withdraw from contract here** link to `/withdrawal`. Guests can use it.

* The customer enters the order number, the e-mail of the order and their name. No reason is asked for.
* A signed-in customer, or a guest who already has access to the order, sees the summary at once. Anyone else
  receives a link by e-mail, valid for 24 hours. The page never tells whether an order exists.
* **Confirm withdrawal from contract** records the withdrawal, and the customer gets an e-mail. For a
  merchandise return it is an acknowledgement with the items, the declaration and its date and time.
* The order is **cancelled** when it still waits for shipping: it needs shipping, its shipping status is pending, no
  shipment has been created for it (not even one not sent yet), it is not awaiting approval, complete or cancelled,
  no file of it has been downloaded and none of its products is marked not returnable. The customer then gets only the
  "order cancelled" e-mail. Its default template has neither the declaration nor the date and time
  of the withdrawal, so add a text to the `OrderCancelled.CustomerNotification` template that covers this case, or
  send the customer the acknowledgement yourself. The order note of the withdrawal has its date and the name and
  e-mail of the person who declared it.
* Any other order gets a **merchandise return** of everything still returnable, marked as a withdrawal from the
  contract in the return list of the admin panels. When nothing is returnable (for example nothing has been
  delivered yet, but the order cannot be cancelled, or the return period has ended), the customer is told that the
  withdrawal is not available online for that order.

**Orders without shipping cannot be withdrawn from online.** An order of downloads, services or reservations only does
not wait for shipping, so it is not cancelled, and it has no delivered shipment, so nothing in it is returnable. The
customer is told that the withdrawal is not available online. If you sell such products, tell your customers how to
withdraw from the contract another way, for example by e-mail, and handle those orders by hand.

Nothing is refunded automatically. Refund the payment within the legal deadline through the payment provider or
offline. For a cancelled order that was paid or authorized, the order note added by the withdrawal reminds the staff
of that; the note of a merchandise return does not, so track the refund deadline of those returns yourself.

A theme that overrides the footer or the order details page shows the link only once it adds the link itself.

## Prior price of a reduction

When a product shows an old price or a discounted price, the product page, quick view and catalog boxes also show
*Lowest price in the 30 days before the reduction*. GrandNode records every change of a product's base price, from
the panels, imports and the API, and computes that price from the history.

Only the base price has a history. Discounts, tier prices, customer group prices, attribute price adjustments and
prices set per currency are not recorded, and a product with its own price in the working currency shows no lowest
price. The history starts with the version that added it: earlier price changes are not known.

## Product safety information

* A brand has **Manufacturer** and **Responsible person in the EU** cards (name, postal address, e-mail or contact
  URL) on its Info tab.
* A product has a translatable **Safety information** field under the full description.

The storefront shows them in a *Product safety* tab of the default and Nordic product layouts, only when at least one
of them is filled in. Fill them in for every consumer product you sell in the EU.

## What the store owner has to do

* Turn on the **Personal data retention** task and set the periods your privacy policy states.
* Turn on the cookie banner and privacy preferences, and check every script you add for consent.
* Publish a privacy policy and conditions of use, and make *'Accept privacy policy' enabled* fit your registration
  flow.
* On an upgraded installation, turn on the withdrawal from the contract, count the return days from the delivery, and
  add the link to any theme that overrides the footer or the order details page.
* Answer access and erasure requests: *Allow users to export account* and *Allow users to delete account* let
  customers do it themselves, and staff can delete a customer in the admin panel. See
  [what stays](#deleting-a-customer) after a deletion.
* Refund withdrawn orders within the deadline.
* Fill in the manufacturer, the responsible person in the EU and the safety information of your products.
