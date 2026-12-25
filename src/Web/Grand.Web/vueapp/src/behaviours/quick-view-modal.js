/*
 * Quick-view modal hooks (was the second inline script in
 * Views/Shared/Partials/ProductQuickView.cshtml).
 *
 * `QuickViewShown` is a method of the shell (the theme's app.js), not a
 * global. It used to be a plain function on window in
 * wwwroot/theme/script/public.common.js; when that file was folded into the
 * shell the call here kept reading `window.*`, and `?.()` swallowed the miss -
 * so opening the quick view silently stopped applying the pre-selected
 * attributes. Which meant the gallery showed the product's default picture
 * instead of the one for the colour that was already ticked.
 *
 * A reservation product's calendar needs no hook: <reservation-picker> comes up
 * with the quick view's markup (views/reservation-picker.js).
 */
import { registerView } from '../views/index'
import { delegate } from './dom'

registerView('quickViewModal', ({ elements }) => {
    delegate('shown.bs.modal', '#' + elements.modalId, () => {
        const shell = window.vm
        if (!shell) return
        shell.QuickViewShown?.()
    })
})
