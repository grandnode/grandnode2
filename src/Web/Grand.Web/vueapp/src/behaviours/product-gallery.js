/*
 * Product image gallery (was Views/Product/Partials/Pictures.cshtml and its
 * Theme.Modern override).
 *
 * The two `gallery-images` registrations differed only in the img classes, and
 * both built their template - and the image array - as a Razor-interpolated JS
 * string. The markup is here, the pictures come in on the payload.
 *
 * Each picture that opens the slideshow is a button, named by the image's alt text - the
 * click handler used to sit on the <img>, out of reach of the keyboard (WCAG 2.1.1).
 */
import { registerComponent } from '../runtime/islands'
import { VueGallerySlideshow } from '../compat/bv-components'
import { registerView } from '../views/index'
import { delegate } from './dom'

const TEMPLATES = {
    main: mainImageId => `<div>
        <button type="button" class="btn p-0 border-0 d-block w-100 text-start" v-for="(image, i) in images" :key="i" @click="index=i">
            <img class="image main-image zoom" id="${mainImageId}" :src="image.url" :alt="image.alt" :title="image.title">
        </button>
        <vue-gallery-slideshow :images="images" :index="index" @close="index=null"></vue-gallery-slideshow>
      </div>`,
    thumb: () => `<div>
        <button type="button" class="btn p-0 border-0" v-for="(image, i) in images" :key="i" @click="index=i">
            <img class="image thumb-image zoom" :src="image.url" :datasrc="image.fullimg" :alt="image.alt" :title="image.title">
        </button>
        <div>
            <vue-gallery-slideshow :images="images" :index="index" @close="index=null"></vue-gallery-slideshow>
        </div>
      </div>`
}

registerView('productGallery', ({ componentName, variant, mainImageId, images }) => {
    registerComponent(componentName, {
        template: TEMPLATES[variant](mainImageId),
        data: () => ({ images, index: null }),
        components: { VueGallerySlideshow }
    })
})

/* Thumbnail strip under the main image: swaps the main image source. */
registerView('galleryThumbnails', ({ mainImageId }) => {
    delegate('click', '[data-gallery-thumb]', thumb => {
        const main = document.getElementById(mainImageId)
        if (main) main.setAttribute('src', thumb.getAttribute('data-src'))
    })
})

/* Theme.Modern's zoom button, which used onclick="zoomImg(this)". */
registerView('imageZoom', () => {
    delegate('click', '[data-zoom-image]', button => {
        const image = button.parentElement?.querySelector('img')
        if (image && window.mediumZoom) {
            window.mediumZoom(image, { background: '#232323', margin: 30 }).open()
        }
    })
})
