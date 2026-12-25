/*
 * Reservation picker: the dates of a day product, or the date and slot of an
 * hour/minute product (was window.Reservation in theme/common.js, three Pikaday
 * instances fed by GetDatesForMonth).
 *
 * The product page and the quick view render the same component:
 *
 *   <reservation-picker :product="..." :shopping-cart-item-id="..." :options="reservationInfo">
 *
 * `product` carries the reservation fields of ProductDetailsModel (the quick view
 * passes its whole model), `options` the routes, the labels and the culture from
 * a `reservationInfo` JSON island - registered under the name the payload gives,
 * because the product page and the quick view modal are on one page.
 *
 * All dates are the store's dates as yyyy-MM-dd strings, as ReservationAvailability
 * answers and the cart reads them back; the browser's time zone never enters.
 * Date objects only appear at UTC midnight, for arithmetic and for display.
 */
import { registerComponent, registerViewModel } from '../runtime/islands'
import { registerView } from './index'
import { axios, notifyRequestError } from './shared'
import './reservation-picker.css'

// IntervalUnit.Day
const BY_DAYS = 10
// ReservationAvailability reads a year of dates at most (a month for hours)
const DAYS_READ = 365
const DAY_MS = 24 * 60 * 60 * 1000
const STALE = Symbol('stale')

const toDate = iso => new Date(iso + 'T00:00:00Z')
const toIso = date => date.toISOString().slice(0, 10)
const addDays = (iso, days) => toIso(new Date(toDate(iso).getTime() + days * DAY_MS))
const monthStart = iso => iso.slice(0, 8) + '01'

function addMonths(iso, months) {
    const date = toDate(monthStart(iso))
    date.setUTCMonth(date.getUTCMonth() + months)
    return toIso(date)
}

const monthEnd = iso => addDays(addMonths(iso, 1), -1)

function localToday() {
    const now = new Date()
    return toIso(new Date(Date.UTC(now.getFullYear(), now.getMonth(), now.getDate())))
}

// the store date of a serialized DateTime; DateTime.MinValue is a date never set
function storeDate(value) {
    const iso = value ? String(value).slice(0, 10) : null
    return iso && !iso.startsWith('0001') ? iso : null
}

function setText(scope, selector, value) {
    if (!value) return
    const el = scope.querySelector(selector)
    if (el) el.innerText = value
}

let pickerSeq = 0

// what the picker starts from: the item edited in the cart, else the first vacant date
function initialState(product) {
    const byDays = product.IntervalUnit === BY_DAYS
    const edited = storeDate(product.RentalStartDateUtc)
    const first = edited || storeDate(product.StartDate) || localToday()
    const today = localToday()
    return {
        month: monthStart(first),
        firstMonth: monthStart(first < today ? first : today),
        parameter: '',
        // by days: start date -> the first and the last end date a range starting on it
        // can take, and the last date of the read that answered it
        firstEndDates: {},
        lastEndDates: {},
        readTo: {},
        readRanges: [],
        // by hours: store date -> its free slots, and the months read
        slots: {},
        readMonths: {},
        start: byDays ? edited : null,
        end: byDays ? storeDate(product.RentalEndDateUtc) : null,
        date: byDays ? null : edited,
        reservationId: byDays ? null : product.RentalReservationId || null
    }
}

const ReservationPicker = {
    props: {
        product: { type: Object, required: true },
        shoppingCartItemId: { type: String, default: null },
        options: { type: Object, required: true }
    },
    data() {
        return {
            uid: 'reservation-picker-' + ++pickerSeq,
            ...initialState(this.product),
            // the date under the pointer, to preview the range it would end
            hover: null,
            loading: 0,
            // a refresh drops what a read started before it answers
            generation: 0
        }
    },
    computed: {
        byDays() {
            return this.product.IntervalUnit === BY_DAYS
        },
        res() {
            return this.options.res
        },
        // a range books one resource whatever its parameter, as the cart does
        parameters() {
            return this.byDays ? [] : this.product.Parameters || []
        },
        // a few values read best as a switch, a long list as a dropdown
        parameterChips() {
            return this.parameters.length <= 6
        },
        dateFormat() {
            return new Intl.DateTimeFormat(this.options.culture, { dateStyle: 'long', timeZone: 'UTC' })
        },
        // the chosen dates with their weekday: a rental starts and ends on a day of the week
        shortDateFormat() {
            return new Intl.DateTimeFormat(this.options.culture,
                { weekday: 'short', day: 'numeric', month: 'short', year: 'numeric', timeZone: 'UTC' })
        },
        today() {
            return localToday()
        },
        hoverEnd() {
            return this.hover && this.isEnd(this.hover) ? this.hover : null
        },
        monthTitle() {
            return new Intl.DateTimeFormat(this.options.culture, { month: 'long', year: 'numeric', timeZone: 'UTC' })
                .format(toDate(this.month))
        },
        weekdays() {
            const format = new Intl.DateTimeFormat(this.options.culture, { weekday: 'short', timeZone: 'UTC' })
            // 2024-01-01 was a Monday, the first day of the week as before
            return [...Array(7).keys()].map(i => format.format(toDate(addDays('2024-01-01', i))))
        },
        cells() {
            const cells = []
            const offset = (toDate(this.month).getUTCDay() + 6) % 7
            const last = monthEnd(this.month)
            // the range chosen, or the one the pointer would choose
            const rangeEnd = this.end || this.hoverEnd
            for (let iso = this.month, n = 1; iso <= last; iso = addDays(iso, 1), n++) {
                cells.push({
                    iso,
                    number: n,
                    column: n === 1 ? offset + 1 : null,
                    enabled: this.selectable(iso),
                    selected: iso === this.start || iso === this.end || iso === this.date,
                    preview: !this.end && iso === this.hoverEnd,
                    inRange: !!(this.start && rangeEnd && iso > this.start && iso < rangeEnd),
                    today: iso === this.today,
                    label: this.dateFormat.format(toDate(iso))
                })
            }
            return cells
        },
        monthIsEmpty() {
            const read = this.byDays
                ? this.readRanges.some(x => x.from <= this.month && monthEnd(this.month) <= x.to)
                : this.readMonths[this.month]
            return read && this.loading === 0 && !this.cells.some(x => x.enabled)
        },
        dateSlots() {
            return (this.date && this.slots[this.date]) || []
        }
    },
    watch: {
        // the quick view keeps the picker when it opens another product, or the same one again
        product() {
            this.generation++
            Object.assign(this, initialState(this.product))
            this.read()
        }
    },
    mounted() {
        this.onBooked = () => this.refresh()
        document.addEventListener('grand:reservation-booked', this.onBooked)
        this.read()
    },
    beforeUnmount() {
        document.removeEventListener('grand:reservation-booked', this.onBooked)
    },
    methods: {
        isStart(iso) {
            return iso in this.lastEndDates
        },
        isEnd(iso) {
            return !!this.start && !this.end && iso >= this.firstEndDates[this.start] && iso <= this.lastEndDates[this.start]
        },
        selectable(iso) {
            return this.byDays ? this.isStart(iso) || this.isEnd(iso) : !!this.slots[iso]?.length
        },
        formatDate(iso) {
            return iso ? this.shortDateFormat.format(toDate(iso)) : '-'
        },
        setParameter(value) {
            if (value === this.parameter) return
            this.parameter = value
            this.refresh()
        },
        pick(iso) {
            if (!this.byDays) {
                this.date = iso
                this.reservationId = null
            } else if (this.isEnd(iso)) {
                this.end = iso
                // the hidden inputs the form posts take the dates on the next render
                this.$nextTick(() => this.reprice())
            } else if (this.isStart(iso)) {
                this.start = iso
                this.end = null
                this.readRun(iso)
            }
        },
        move(months) {
            this.month = addMonths(this.month, months)
            this.read()
        },
        // what was free is not any more: a parameter changed, or the cart took a range or a slot
        refresh() {
            this.generation++
            Object.assign(this, {
                firstEndDates: {}, lastEndDates: {}, readTo: {}, readRanges: [], slots: {}, readMonths: {},
                start: null, end: null, reservationId: null
            })
            this.read()
        },
        read() {
            if (this.byDays) this.readDays(this.month)
            else this.readSlots(this.month)
        },
        // resolves to the dates read, null when the read failed, STALE when a refresh came first
        request(from, to) {
            const generation = this.generation
            this.loading++
            return axios.get(this.options.routes.availability, {
                params: {
                    productId: this.product.Id,
                    from,
                    to,
                    parameter: this.parameter || null,
                    shoppingCartItemId: this.shoppingCartItemId || null
                }
            })
                .then(({ data }) => data)
                .catch(error => {
                    notifyRequestError(error, this.res.warning)
                    return null
                })
                // what a refresh replaced is left alone: it belongs to the reads started after it
                .then(dates => (generation === this.generation ? dates : STALE))
                .finally(() => this.loading--)
        },
        // a year from the month shown, unless a read already covers the month
        readDays(month) {
            if (this.readRanges.some(x => x.from <= month && monthEnd(month) <= x.to)) return
            this.readDaysFrom(month)
        },
        readDaysFrom(from) {
            const range = { from, to: addDays(from, DAYS_READ) }
            this.readRanges.push(range)
            return this.request(range.from, range.to).then(dates => {
                if (dates === STALE) return
                if (!dates) {
                    this.readRanges = this.readRanges.filter(x => x !== range)
                    return
                }
                // a run is followed only within the dates read, so the latest last end date is the true one
                // the first end date is the product's minimum length, the same in every read
                dates.forEach(({ Date: date, FirstEndDate: firstEndDate, LastEndDate: lastEndDate }) => {
                    this.firstEndDates[date] = firstEndDate
                    if (!(date in this.lastEndDates) || lastEndDate > this.lastEndDates[date]) {
                        this.lastEndDates[date] = lastEndDate
                        this.readTo[date] = range.to
                    }
                })
            })
        },
        // a start whose run reaches the end of its read may go further: read on from it
        readRun(start) {
            if (this.lastEndDates[start] >= this.readTo[start]) this.readDaysFrom(start)
        },
        readSlots(month) {
            if (this.readMonths[month]) return
            this.readMonths[month] = true
            this.request(month, monthEnd(month)).then(dates => {
                if (dates === STALE) return
                if (!dates) {
                    delete this.readMonths[month]
                    return
                }
                dates.forEach(({ Date: date, Slots: slots }) => { this.slots[date] = slots })
                // the slots are shown at once: the first date of the month with any, unless one is chosen
                const chosen = this.date && this.slots[this.date]?.length
                if (!chosen && month === this.month && (!this.date || this.date.startsWith(month.slice(0, 8))))
                    this.date = dates.find(x => x.Slots.length)?.Date || this.date
            })
        },
        // the price of a range depends on its dates
        reprice() {
            const form = this.$el.closest('form')
            if (!form) return
            // the quick view repeats the price element of the page behind it
            const scope = this.$el.closest('.modal') || document
            const id = this.product.Id
            axios.post(this.options.routes.attributeChange, new FormData(form), { params: { productId: id } })
                .then(({ data }) => {
                    // the price element carries both classes on one node in some themes and nests them in others
                    const price = scope.querySelector(`.price-value-${id} .actual-price`)
                        || scope.querySelector(`.price-value-${id}`)
                    if (data.price && price) price.innerText = data.price
                    setText(scope, '#sku-' + id, data.sku)
                    setText(scope, '#mpn-' + id, data.mpn)
                    setText(scope, '#gtin-' + id, data.gtin)
                })
                .catch(error => notifyRequestError(error, this.res.warning))
        }
    },
    template: `
<div class="reservation-info">
    <div v-if="parameters.length" class="reservation-parameter mb-2">
        <template v-if="parameterChips">
            <span :id="uid + '-parameter'" class="col-form-label">{{ res.parameter }}:</span>
            <div class="reservation-chips" role="group" :aria-labelledby="uid + '-parameter'">
                <button v-for="item in parameters" :key="item.Value" type="button" class="btn btn-sm reservation-chip"
                        :class="{ 'is-selected': parameter === item.Value }" :aria-pressed="parameter === item.Value"
                        @click="setParameter(item.Value)">{{ item.Value ? item.Text : res.all }}</button>
            </div>
        </template>
        <template v-else>
            <label :for="uid + '-parameter'" class="col-form-label">{{ res.parameter }}:</label>
            <select :id="uid + '-parameter'" v-model="parameter" class="form-select" @change="refresh">
                <option v-for="item in parameters" :key="item.Value" :value="item.Value">{{ item.Value ? item.Text : res.all }}</option>
            </select>
        </template>
    </div>
    <h5 v-if="!byDays">{{ res.date }}:</h5>
    <div class="reservation-calendar" :aria-busy="loading > 0">
        <div class="reservation-calendar__head">
            <button type="button" class="btn btn-sm reservation-calendar__nav" :disabled="month <= firstMonth"
                    :aria-label="res.previous" @click="move(-1)">
                <i class="bi bi-chevron-left" aria-hidden="true"></i>
            </button>
            <span class="reservation-calendar__title" aria-live="polite">{{ monthTitle }}</span>
            <button type="button" class="btn btn-sm reservation-calendar__nav" :aria-label="res.next" @click="move(1)">
                <i class="bi bi-chevron-right" aria-hidden="true"></i>
            </button>
        </div>
        <div class="reservation-calendar__grid" @mouseleave="hover = null">
            <span v-for="weekday in weekdays" :key="weekday" class="reservation-calendar__weekday" aria-hidden="true">{{ weekday }}</span>
            <button v-for="cell in cells" :key="cell.iso" type="button" class="reservation-calendar__day"
                    :class="{ 'is-selected': cell.selected, 'is-preview': cell.preview, 'is-in-range': cell.inRange, 'is-today': cell.today }"
                    :style="cell.column ? { gridColumnStart: cell.column } : null"
                    :disabled="!cell.enabled" :aria-pressed="cell.selected" :aria-label="cell.label"
                    @mouseenter="hover = cell.iso" @focus="hover = cell.iso"
                    @click="pick(cell.iso)">{{ cell.number }}</button>
        </div>
        <p v-if="monthIsEmpty" class="reservation-calendar__empty">{{ res.noAvailableReservations }}</p>
    </div>
    <template v-if="byDays">
        <div class="reservation-dates" aria-live="polite">
            <div class="reservation-dates__field" :class="{ 'is-active': !start || end }">
                <span class="reservation-dates__label">{{ res.startDate }}</span>
                <span class="reservation-dates__value">{{ formatDate(start) }}</span>
            </div>
            <div class="reservation-dates__field" :class="{ 'is-active': start && !end }">
                <span class="reservation-dates__label">{{ res.endDate }}</span>
                <span class="reservation-dates__value" :class="{ 'is-preview': !end && hoverEnd }">{{ formatDate(end || hoverEnd) }}</span>
            </div>
        </div>
        <input type="hidden" name="reservationDatepickerFrom" :value="start || ''"/>
        <input type="hidden" name="reservationDatepickerTo" :value="end || ''"/>
    </template>
    <template v-else-if="date">
        <h5 class="mt-2">{{ res.hour }}:</h5>
        <div class="reservation-slots">
            <template v-for="slot in dateSlots" :key="slot.Id">
                <input :id="uid + '-' + slot.Id" v-model="reservationId" class="btn-check" type="radio"
                       name="Reservation" :value="slot.Id"/>
                <label class="btn btn-sm reservation-chip reservation-slot" :for="uid + '-' + slot.Id">
                    <span class="reservation-slot__time">{{ slot.Time }}</span>
                    <span v-if="slot.Parameter && !parameter" class="reservation-slot__parameter">{{ slot.Parameter }}</span>
                </label>
            </template>
            <span v-if="!dateSlots.length && loading === 0">{{ res.noAvailableReservations }}</span>
        </div>
    </template>
</div>`
}

registerComponent('reservation-picker', ReservationPicker)

registerView('reservationInfo', ({ name, ...viewModel }) => {
    registerViewModel(name, viewModel)
})
