/*
 * "Are you sure?" then POST, then reflect the result in the page
 * (was the lesson-approval script in Views/Course/Lesson.cshtml).
 */
import { registerView } from '../views/index'
import { axios, formData, notifyRequestError } from '../views/shared'
import { delegate } from './dom'

registerView('confirmPost', ({ route, elements, res }) => {
    delegate('click', '#' + elements.buttonId, button => {
        if (!window.confirm(res.areYouSure)) return

        // no second request while the first one is on its way
        button.disabled = true
        // the controller validates the antiforgery token on every POST
        axios.post(route, formData())
            .then(response => {
                // result is false when the lesson is not open to this customer any more
                if (!response.data?.result) {
                    button.disabled = false
                    return
                }
                button.style.display = 'none'
                const check = elements.checkId && document.getElementById(elements.checkId)
                if (check) check.checked = true
                const done = elements.doneId && document.getElementById(elements.doneId)
                if (done) {
                    done.classList.remove('d-none')
                    // the button that had the focus is gone; the note takes it, so a screen reader reads it
                    done.focus()
                }
            })
            .catch(error => {
                button.disabled = false
                notifyRequestError(error, res.warning)
            })
    })
})
