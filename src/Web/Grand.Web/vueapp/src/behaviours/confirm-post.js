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

        // the controller validates the antiforgery token on every POST
        axios.post(route, formData())
            .then(response => {
                // result is false when the lesson is not open to this customer any more
                if (!response.data?.result) return
                button.style.display = 'none'
                const check = document.getElementById(elements.checkId)
                if (check) check.checked = true
            })
            .catch(error => notifyRequestError(error, res.warning))
    })
})
