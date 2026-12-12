/*
 * $bvToast.toast() - the toast helper the view scripts still call, rendered
 * with plain Bootstrap 5 toast markup.
 */

/* ---------------------------------- toasts -------------------------------- */

let toasterEl = null

function toaster() {
    if (!toasterEl) {
        toasterEl = document.createElement('div')
        toasterEl.className = 'toast-container position-fixed top-0 end-0 p-3'
        toasterEl.style.zIndex = '1090'
        document.body.appendChild(toasterEl)
    }
    return toasterEl
}

function res(key, fallback) {
    return window.grandRes?.[key] || fallback
}

/*
 * Accessibility (WCAG 2.2.1, 4.1.3): an error is announced at once (role=alert) and stays
 * until it is closed; anything else is announced politely (role=status) and its timer
 * stops while the pointer or the keyboard focus is on it, so it cannot vanish mid-read.
 * The text goes in after the empty live region is in the page - a region inserted with
 * its content already inside is not reliably announced.
 */
export const $bvToast = {
    toast(message, options = {}) {
        const variant = options.variant || 'info'
        const isError = variant === 'danger'
        const el = document.createElement('div')
        el.className = 'toast show align-items-center border-' + variant
        el.setAttribute('role', isError ? 'alert' : 'status')
        el.setAttribute('aria-atomic', 'true')

        const header = document.createElement('div')
        header.className = 'toast-header text-bg-' + variant
        const title = document.createElement('strong')
        title.className = 'me-auto'
        const closeBtn = document.createElement('button')
        closeBtn.type = 'button'
        closeBtn.className = 'btn-close btn-close-white ms-2'
        closeBtn.setAttribute('aria-label', res('close', 'Close'))
        closeBtn.addEventListener('click', () => el.remove())
        header.appendChild(title)
        header.appendChild(closeBtn)
        el.appendChild(header)

        const body = document.createElement('div')
        body.className = 'toast-body'
        el.appendChild(body)
        toaster().appendChild(el)

        requestAnimationFrame(() => {
            title.innerText = options.title || (isError ? res('error', '') : res('notification', ''))
            if (options.href) {
                const link = document.createElement('a')
                link.href = options.href
                link.innerText = message
                body.appendChild(link)
            } else {
                body.innerText = message
            }
        })

        if (options.noAutoHide || isError) return
        const delay = options.autoHideDelay || 5000
        let timer = setTimeout(() => el.remove(), delay)
        const pause = () => clearTimeout(timer)
        const resume = () => {
            if (el.matches(':hover') || el.contains(document.activeElement)) return
            clearTimeout(timer)
            timer = setTimeout(() => el.remove(), delay)
        }
        el.addEventListener('mouseenter', pause)
        el.addEventListener('focusin', pause)
        el.addEventListener('mouseleave', resume)
        el.addEventListener('focusout', () => setTimeout(resume))
    }
}

