/*
 * Carousels - the home-page slider of Widgets.Slider.
 *
 * Auto-advancing ones a visitor can stop (WCAG 2.2.2). A carousel opts in with
 * data-autoplay="<ms>" instead of data-bs-ride: Bootstrap's own ride restarts on every
 * mouseleave and after every indicator click, so a pause button built on
 * carousel.pause() would not hold.
 *
 * Here the carousel moves on only while nobody is looking at it: never while the
 * pointer is over it or keyboard focus is inside it, never once its
 * [data-carousel-toggle] button was pressed, and not at all to begin with when the
 * visitor asked the system for reduced motion.
 */
import * as bootstrap from 'bootstrap'

const reducedMotion = window.matchMedia?.('(prefers-reduced-motion: reduce)')

function setUp(element) {
    const interval = parseInt(element.dataset.autoplay) || 5000
    const carousel = bootstrap.Carousel.getOrCreateInstance(element, { ride: false, interval: false, pause: false })
    const toggle = element.querySelector('[data-carousel-toggle]')
    let stopped = !!reducedMotion?.matches
    let held = false

    function render() {
        if (!toggle) return
        toggle.setAttribute('aria-label', stopped ? toggle.dataset.playLabel : toggle.dataset.pauseLabel)
        toggle.querySelector('i')?.classList.toggle('bi-play-fill', stopped)
        toggle.querySelector('i')?.classList.toggle('bi-pause-fill', !stopped)
    }

    setInterval(() => {
        if (!stopped && !held && !document.hidden) carousel.next()
    }, interval)

    element.addEventListener('mouseenter', () => { held = true })
    element.addEventListener('mouseleave', () => { held = element.contains(document.activeElement) })
    element.addEventListener('focusin', () => { held = true })
    element.addEventListener('focusout', event => { held = element.contains(event.relatedTarget) || element.matches(':hover') })
    toggle?.addEventListener('click', () => {
        stopped = !stopped
        render()
    })
    render()
}

function init() {
    document.querySelectorAll('.carousel[data-autoplay]').forEach(setUp)
}

/*
 * A slide with a link opens it on a click anywhere but the caption's own links and
 * buttons. This was an inline onclick on the slide; the caption covers the whole slide,
 * so a plain link under it could not be clicked. Keyboard users get the slide's own
 * anchor, which shows when it is focused.
 */
document.addEventListener('click', event => {
    const slide = event.target.closest?.('[data-slide-link]')
    if (!slide || event.target.closest('a, button')) return
    window.location.href = slide.dataset.slideLink
})

if (document.readyState === 'loading') document.addEventListener('DOMContentLoaded', init)
else init()
