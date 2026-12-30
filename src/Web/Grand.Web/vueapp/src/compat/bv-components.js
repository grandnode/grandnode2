import { h } from 'vue'
import { res } from './resources'

/*
 * The handful of Vue components the storefront still needs.
 *
 * Everything Bootstrap 5 provides natively - modals, offcanvas drawers,
 * collapse, tabs, dropdowns, tooltips, carousels and the plain layout
 * wrappers - is now plain markup driven by Bootstrap's own JavaScript. What
 * is left are widgets Bootstrap has no equivalent for.
 */

/*
 * Read-only, the stars are one image named "<label> <value> / <stars>" - an aria-label on
 * a plain span is ignored by screen readers. Editable, they are a radio group of buttons,
 * reachable with Tab and moved with the arrow keys; the stars used to be bare <i>
 * elements a keyboard could not select (WCAG 2.1.1). The label comes from aria-label or
 * aria-labelledby on the element, else the localized "Rating".
 */

const BFormRating = {
    name: 'BFormRating',
    inheritAttrs: false,
    props: {
        modelValue: { type: [Number, String], default: null },
        value: { type: [Number, String], default: null },
        variant: { type: String, default: null },
        noBorder: Boolean,
        size: { type: String, default: null },
        showValue: Boolean,
        precision: { type: [Number, String], default: 0 },
        readonly: Boolean,
        inline: Boolean,
        stars: { type: [Number, String], default: 5 },
        id: { type: String, default: null }
    },
    emits: ['update:modelValue', 'change', 'input'],
    computed: {
        current() {
            const v = this.modelValue !== null && this.modelValue !== undefined && this.modelValue !== ''
                ? this.modelValue
                : this.value
            const n = parseFloat(v)
            return isNaN(n) ? 0 : n
        },
        starList() {
            const list = []
            const count = parseInt(this.stars) || 5
            for (let i = 1; i <= count; i++) {
                let icon = 'bi-star'
                if (this.current >= i - 0.25) icon = 'bi-star-fill'
                else if (this.current >= i - 0.75) icon = 'bi-star-half'
                list.push({ index: i, icon })
            }
            return list
        },
        displayValue() {
            const p = parseInt(this.precision) || 0
            return this.current.toFixed(p)
        },
        count() {
            return parseInt(this.stars) || 5
        },
        label() {
            return this.$attrs['aria-label'] || res('rating', 'Rating')
        },
        rootAttrs() {
            const rest = { ...this.$attrs }
            delete rest['aria-label']
            delete rest['aria-valuenow']
            if (this.readonly) {
                return { ...rest, role: 'img', 'aria-label': `${this.label} ${this.displayValue} / ${this.count}` }
            }
            return rest['aria-labelledby']
                ? { ...rest, role: 'radiogroup' }
                : { ...rest, role: 'radiogroup', 'aria-label': this.label }
        },
        //the one star the Tab key lands on: the selected one, or the first
        focusIndex() {
            const selected = Math.round(this.current)
            return selected >= 1 && selected <= this.count ? selected : 1
        }
    },
    methods: {
        setValue(i) {
            if (this.readonly) return
            this.$emit('update:modelValue', i)
            this.$emit('input', i)
            this.$emit('change', i)
        },
        onKey(event) {
            const step = { ArrowRight: 1, ArrowUp: 1, ArrowLeft: -1, ArrowDown: -1 }[event.key]
            if (!step) return
            event.preventDefault()
            const next = Math.min(this.count, Math.max(1, this.focusIndex + step))
            this.setValue(next)
            this.$nextTick(() => this.$refs.star?.[next - 1]?.focus())
        }
    },
    template: `
        <span :id="id" v-bind="rootAttrs" :class="['b-rating', inline ? 'd-inline-flex' : 'd-flex', 'align-items-center', noBorder ? '' : 'border rounded', size ? 'b-rating-' + size : '']">
            <template v-if="readonly">
                <i v-for="star in starList" :key="star.index" aria-hidden="true"
                   :class="['bi', star.icon, variant ? 'text-' + variant : '', 'mx-1']"></i>
                <span v-if="showValue" class="b-rating-value ms-1" aria-hidden="true">{{ displayValue }}</span>
            </template>
            <template v-else>
                <button v-for="star in starList" :key="star.index" ref="star" type="button"
                        class="b-rating-star btn btn-link p-0 mx-1 lh-1" role="radio"
                        :aria-checked="String(Math.round(current) === star.index)"
                        :aria-label="star.index + ' / ' + count"
                        :tabindex="star.index === focusIndex ? 0 : -1"
                        @click="setValue(star.index)" @keydown="onKey">
                    <i :class="['bi', star.icon, variant ? 'text-' + variant : '']" aria-hidden="true"></i>
                </button>
                <span v-if="showValue" class="b-rating-value ms-1" aria-hidden="true">{{ displayValue }}</span>
            </template>
        </span>`
}

/* -------------------------------- countdown -------------------------------- */

const Countdown = {
    name: 'Countdown',
    props: { endTime: { type: [Number, String], default: 0 } },
    data() {
        return { now: Date.now() }
    },
    computed: {
        remaining() {
            return Math.max(0, parseFloat(this.endTime) - this.now)
        },
        finished() {
            return this.remaining <= 0
        },
        timeObj() {
            const total = Math.floor(this.remaining / 1000)
            const pad = n => (n < 10 ? '0' + n : String(n))
            return {
                d: String(Math.floor(total / 86400)),
                h: pad(Math.floor((total % 86400) / 3600)),
                m: pad(Math.floor((total % 3600) / 60)),
                s: pad(total % 60)
            }
        }
    },
    mounted() {
        this._t = setInterval(() => { this.now = Date.now() }, 1000)
    },
    beforeUnmount() {
        clearInterval(this._t)
    },
    render() {
        //the slot is wrapped in a span the theme lays out and puts the ":" separators in
        if (this.finished) {
            return h('span', this.$slots.finish ? this.$slots.finish() : [])
        }
        return h('span', this.$slots.process ? this.$slots.process({ timeObj: this.timeObj }) : [])
    }
}

/* ---------------------------- gallery slideshow ----------------------------- */

const VueGallerySlideshow = {
    name: 'VueGallerySlideshow',
    props: {
        images: { type: Array, default: () => [] },
        index: { type: Number, default: null }
    },
    emits: ['close'],
    computed: {
        visible() {
            return this.index !== null && this.index !== undefined && this.images.length > 0
        },
        current() {
            const img = this.images[this.index] || {}
            return typeof img === 'string' ? img : (img.fullimg || img.url)
        },
        currentAlt() {
            const img = this.images[this.index] || {}
            return typeof img === 'string' ? '' : (img.alt || '')
        }
    },
    data() {
        return { localIndex: null, opener: null }
    },
    watch: {
        index(v) {
            this.localIndex = v
        },
        //a dialog: focus moves into it on open, Escape closes it, and focus goes back to
        //whatever opened it - it used to stay on the page underneath (WCAG 2.4.3)
        visible(open) {
            if (open) {
                this.opener = document.activeElement
                document.addEventListener('keydown', this.onKey)
                this.$nextTick(() => this.$refs.close?.focus())
            } else {
                document.removeEventListener('keydown', this.onKey)
                this.opener?.focus?.()
                this.opener = null
            }
        }
    },
    beforeUnmount() {
        document.removeEventListener('keydown', this.onKey)
    },
    methods: {
        res,
        onKey(event) {
            if (event.key === 'Tab') {
                //keep Tab inside the dialog
                const items = [...this.$el.querySelectorAll('button')]
                const at = items.indexOf(document.activeElement)
                const next = (at + (event.shiftKey ? -1 : 1) + items.length) % items.length
                event.preventDefault()
                items[next]?.focus()
            } else if (event.key === 'Escape') this.$emit('close')
            else if (event.key === 'ArrowLeft' && this.index > 0) this.goTo(this.index - 1)
            else if (event.key === 'ArrowRight' && this.index < this.images.length - 1) this.goTo(this.index + 1)
        },
        thumb(img) {
            return typeof img === 'string' ? img : img.url
        },
        prev() {
            if (this.index > 0) this.$parent.index = this.index - 1
        },
        next() {
            if (this.index < this.images.length - 1) this.$parent.index = this.index + 1
        },
        goTo(i) {
            this.$parent.index = i
            //the arrow just used disappears at either end of the list: hand focus to the
            //other arrow (or Close) instead of letting it fall out of the dialog to <body>
            this.$nextTick(() => {
                if (this.$el?.contains?.(document.activeElement)) return
                const arrow = this.$el?.querySelector?.('[data-gallery-arrow]')
                ;(arrow || this.$refs.close)?.focus()
            })
        }
    },
    template: `
        <div v-if="visible" class="vgs" role="dialog" aria-modal="true" :aria-label="currentAlt || null"
             style="position:fixed;inset:0;background:rgba(0,0,0,.85);z-index:1100;display:flex;flex-direction:column;align-items:center;justify-content:center;overscroll-behavior:contain;"
             @click.self="$emit('close')">
            <button ref="close" type="button" class="btn-close btn-close-white" style="position:absolute;top:1rem;right:1rem;" :aria-label="res('close', 'Close')" @click="$emit('close')"></button>
            <button v-if="index > 0" type="button" data-gallery-arrow class="btn btn-dark" style="position:absolute;left:1rem;top:50%;transform:translateY(-50%);" :aria-label="res('previous', 'Previous')" @click="goTo(index - 1)"><span aria-hidden="true">&#10094;</span></button>
            <img :src="current" :alt="currentAlt" style="max-width:90vw;max-height:75vh;object-fit:contain;">
            <button v-if="index < images.length - 1" type="button" data-gallery-arrow class="btn btn-dark" style="position:absolute;right:1rem;top:50%;transform:translateY(-50%);" :aria-label="res('next', 'Next')" @click="goTo(index + 1)"><span aria-hidden="true">&#10095;</span></button>
            <div style="display:flex;gap:.5rem;margin-top:1rem;max-width:90vw;overflow-x:auto;">
                <button v-for="(img, i) in images" :key="i" type="button" class="btn p-0 border-0"
                        :aria-label="(i + 1) + ' / ' + images.length" :aria-current="i === index ? 'true' : null"
                        @click="goTo(i)">
                    <img :src="thumb(img)" alt="" :style="{ height: '3.5rem', opacity: i === index ? 1 : 0.5 }">
                </button>
            </div>
        </div>`
}

/* ------------------------------- registration ------------------------------ */

export function registerBvComponents(app) {
    app.component('b-form-rating', BFormRating)
    app.component('countdown', Countdown)
    app.component('vue-gallery-slideshow', VueGallerySlideshow)
}

export { VueGallerySlideshow }
