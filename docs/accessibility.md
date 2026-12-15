# Accessibility

What the GrandNode storefront does for accessibility, and what a store owner still has to do. This
matters most for shops that sell to consumers in the EU. The European Accessibility Act (Directive
(EU) 2019/882) has applied to e-commerce services since 28 June 2025. Its harmonised standard,
EN 301 549, refers to WCAG 2.1 level AA.

The Act puts the obligation on whoever offers the service, so on the store, not on the software it
runs on. GrandNode gives you a storefront built to meet WCAG 2.1 AA. Whether your store meets it
depends on your theme changes, your content and the plugins you add. The admin panels are staff
tools and are not covered.

## What the storefront provides

The default theme, Modern and Nordic all share these:

* **Keyboard.** Every control works without a mouse: the header menu, search, account, cart, wishlist
  and compare buttons, the review votes and star ratings, product pictures and the picture gallery.
  A skip link jumps to the main content. Focus is always visible as a ring around the control.
* **Screen readers.** The page has landmarks (banner, navigation, main) and icon buttons have names.
  Labels, button text and announcements are translated resources, so they follow the store's
  language. Notifications are announced: errors right away, other messages politely.
* **Forms.** Fields have labels and `autocomplete` tokens, so browsers can fill in names,
  addresses, e-mails and passwords. A field that fails validation is marked as invalid and
  described by its message, and a rejected submit moves focus to the first field to fix.
* **Time and motion.** Error notifications stay until they are closed, and other notifications
  pause while the pointer or focus is on them. The home-page slider has a pause button and stops
  while hovered or focused. Visitors who set "reduce motion" in their system get no animations, and
  the slider does not move on its own.
* **Contrast.** Text and controls meet the AA contrast ratios in the light and the dark mode.
  Zoom and text resizing are never blocked.

## What the store owner has to do

* **Content.** Give every product, category and slide picture a meaningful alternate text: the
  *Picture alternate text* field in the admin panel. Write link and button text that makes sense
  on its own.
  Use real headings in pages, blog posts and descriptions instead of bold paragraphs.
* **Slides and banners.** Do not put essential text only inside an image. Give each slide a name:
  keyboard and screen reader users get it as the slide's link text.
* **Theme changes.** If you change colours, check that text keeps 4.5:1 against its background
  (3:1 for large text and for borders of controls). Do not remove focus outlines.
* **Plugins and widgets.** Third-party plugins, chat widgets and payment pages are outside
  GrandNode's control. Check them as well, because they are part of your service.
* **Accessibility statement.** The Act requires you to publish information on how your service
  meets the accessibility requirements. Create a page (Content → Landing pages), link it from
  the footer, and cover at least the following:
  * the standard you follow (WCAG 2.1 level AA, EN 301 549),
  * what is known not to be accessible yet, and the alternative you offer,
  * how a customer can report a problem or ask for the information in another format,
  * the national authority that enforces the Act in your country,
  * the date the statement was prepared or last reviewed.

## Checking a store

Automated tools find only part of the problems, so use them together with a manual check:

1. Run an automated audit (Lighthouse or axe DevTools in the browser) on the home page, a
   category, a product, the cart, each checkout step and the account pages.
2. Unplug the mouse and go through a purchase with Tab, Shift+Tab, Enter, Space, the arrow keys
   and Escape. Every control should be reachable and its focus visible.
3. Zoom the browser to 200% and narrow the window to 320 px. Nothing should be cut off or need
   sideways scrolling.
4. Listen to a page with a screen reader (NVDA on Windows, VoiceOver on macOS and iOS, TalkBack on
   Android) and check that the controls and messages make sense.
