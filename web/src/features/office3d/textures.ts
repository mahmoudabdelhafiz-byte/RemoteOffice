import * as THREE from 'three'

const FONT = "'Schibsted Grotesk Variable', system-ui, sans-serif"

function canvas(w: number, h: number) {
  const c = document.createElement('canvas')
  c.width = w
  c.height = h
  return { c, g: c.getContext('2d')! }
}

function texture(c: HTMLCanvasElement) {
  const t = new THREE.CanvasTexture(c)
  t.colorSpace = THREE.SRGBColorSpace
  t.anisotropy = 4
  return t
}

/** Cut text to fit a width, with an ellipsis. */
function fit(g: CanvasRenderingContext2D, text: string, width: number) {
  if (g.measureText(text).width <= width) return text
  let t = text
  while (t.length > 1 && g.measureText(`${t}…`).width > width) t = t.slice(0, -1)
  return `${t}…`
}

/** A room name painted on the floor: lies flat, never turns with the camera. */
export function floorLabel(text: string, ink: string) {
  const { c, g } = canvas(512, 96)
  g.font = `600 62px ${FONT}`
  g.fillStyle = ink
  g.globalAlpha = 0.8
  g.textBaseline = 'middle'
  g.fillText(fit(g, text, 500), 6, 50)
  return texture(c)
}

/** A person's name above their head. */
export function nameTag(text: string, color: string) {
  const { c, g } = canvas(256, 64)
  g.font = `600 30px ${FONT}`
  const label = fit(g, text, 220)
  const w = Math.min(250, g.measureText(label).width + 30)
  const x = (256 - w) / 2
  g.fillStyle = 'rgba(255,255,255,0.92)'
  g.beginPath()
  g.roundRect(x, 10, w, 44, 22)
  g.fill()
  g.fillStyle = color
  g.beginPath()
  g.arc(x + 14, 32, 6, 0, Math.PI * 2)
  g.fill()
  g.fillStyle = '#1f2a33'
  g.textBaseline = 'middle'
  g.fillText(label, x + 26, 33)
  return texture(c)
}

/** "Knock knock" / "Waiting" speech bubble. */
export function bubble(text: string, waiting: boolean) {
  const { c, g } = canvas(256, 80)
  g.fillStyle = waiting ? '#fff6e5' : '#ffffff'
  g.strokeStyle = '#1f2a33'
  g.lineWidth = 3
  g.beginPath()
  g.roundRect(8, 6, 240, 52, 14)
  g.moveTo(118, 58)
  g.lineTo(128, 74)
  g.lineTo(138, 58)
  g.fill()
  g.stroke()
  g.font = `600 28px ${FONT}`
  g.fillStyle = '#1f2a33'
  g.textAlign = 'center'
  g.textBaseline = 'middle'
  g.fillText(text, 128, 33)
  return texture(c)
}

/** Draws an image into a texture once it loads (logos, photos). Same-origin URLs only. */
function withImage(url: string | null, draw: (g: CanvasRenderingContext2D, img: HTMLImageElement | null) => void, w: number, h: number) {
  const { c, g } = canvas(w, h)
  draw(g, null)
  const t = texture(c)
  if (url) {
    const img = new Image()
    img.onload = () => {
      g.clearRect(0, 0, w, h)
      draw(g, img)
      t.needsUpdate = true
    }
    img.src = url
  }
  return t
}

function contain(g: CanvasRenderingContext2D, img: HTMLImageElement, x: number, y: number, w: number, h: number) {
  const s = Math.min(w / img.naturalWidth, h / img.naturalHeight)
  const dw = img.naturalWidth * s
  const dh = img.naturalHeight * s
  g.drawImage(img, x + (w - dw) / 2, y + (h - dh) / 2, dw, dh)
}

function cover(g: CanvasRenderingContext2D, img: HTMLImageElement, w: number, h: number) {
  const s = Math.max(w / img.naturalWidth, h / img.naturalHeight)
  const dw = img.naturalWidth * s
  const dh = img.naturalHeight * s
  g.drawImage(img, (w - dw) / 2, (h - dh) / 2, dw, dh)
}

/** The company sign at the top of the floor. */
export function companySign(company: string, office: string, logoUrl: string | null, brand: string, ink: string) {
  return withImage(logoUrl, (g, img) => {
    g.fillStyle = brand
    g.fillRect(0, 0, 1024, 192)
    let x = 40
    if (img) {
      g.fillStyle = '#ffffff'
      g.beginPath()
      g.roundRect(32, 28, 136, 136, 18)
      g.fill()
      contain(g, img, 44, 40, 112, 112)
      x = 196
    }
    g.fillStyle = ink
    g.textBaseline = 'alphabetic'
    g.font = `700 70px ${FONT}`
    g.fillText(fit(g, company, 1000 - x), x, 100)
    g.globalAlpha = 0.8
    g.font = `500 40px ${FONT}`
    g.fillText(fit(g, office, 1000 - x), x, 154)
    g.globalAlpha = 1
  }, 1024, 192)
}

/** Meeting room screen: the company logo, or its name. */
export function meetingScreen(company: string, logoUrl: string | null) {
  return withImage(logoUrl, (g, img) => {
    const grad = g.createLinearGradient(0, 0, 0, 288)
    grad.addColorStop(0, '#2a3a47')
    grad.addColorStop(1, '#16202a')
    g.fillStyle = grad
    g.fillRect(0, 0, 512, 288)
    if (img) {
      g.fillStyle = '#ffffff'
      g.beginPath()
      g.roundRect(156, 54, 200, 180, 16)
      g.fill()
      contain(g, img, 170, 66, 172, 156)
    } else {
      g.fillStyle = '#ffffff'
      g.font = `700 46px ${FONT}`
      g.textAlign = 'center'
      g.textBaseline = 'middle'
      g.fillText(fit(g, company, 460), 256, 144)
    }
  }, 512, 288)
}

/** A picture in a frame: the person's own photo, the logo, or a plain mat. */
export function framePicture(url: string | null, fallback: string) {
  return withImage(url, (g, img) => {
    g.fillStyle = fallback
    g.fillRect(0, 0, 256, 256)
    if (img) cover(g, img, 256, 256)
  }, 256, 256)
}

export function logoPicture(url: string | null) {
  return withImage(url, (g, img) => {
    g.fillStyle = '#ffffff'
    g.fillRect(0, 0, 256, 256)
    if (img) contain(g, img, 24, 24, 208, 208)
  }, 256, 256)
}

export function whiteboard(label: string | null) {
  const { c, g } = canvas(384, 256)
  g.fillStyle = '#fbfcfc'
  g.fillRect(0, 0, 384, 256)
  g.strokeStyle = '#4a58c9'
  g.lineWidth = 5
  g.beginPath()
  g.moveTo(40, 170)
  g.bezierCurveTo(110, 90, 180, 210, 330, 110)
  g.stroke()
  if (label) {
    g.font = `600 34px ${FONT}`
    g.fillStyle = '#1f2a33'
    g.fillText(fit(g, label, 320), 32, 60)
  }
  return texture(c)
}

export function worldMap() {
  const { c, g } = canvas(384, 224)
  g.fillStyle = '#cfe3ec'
  g.fillRect(0, 0, 384, 224)
  g.fillStyle = '#8fb58a'
  for (const [x, y, rx, ry] of [[90, 70, 55, 35], [110, 150, 25, 45], [200, 70, 35, 30], [215, 135, 28, 42], [290, 80, 60, 35], [320, 165, 25, 15]] as const) {
    g.beginPath()
    g.ellipse(x, y, rx, ry, 0, 0, Math.PI * 2)
    g.fill()
  }
  return texture(c)
}

export function clockFace() {
  const { c, g } = canvas(128, 128)
  g.fillStyle = '#ffffff'
  g.beginPath()
  g.arc(64, 64, 60, 0, Math.PI * 2)
  g.fill()
  g.strokeStyle = '#1f2a33'
  g.lineWidth = 4
  const now = new Date()
  const hand = (angle: number, len: number) => {
    g.beginPath()
    g.moveTo(64, 64)
    g.lineTo(64 + Math.sin(angle) * len, 64 - Math.cos(angle) * len)
    g.stroke()
  }
  hand(((now.getHours() % 12) + now.getMinutes() / 60) * (Math.PI / 6), 30)
  hand(now.getMinutes() * (Math.PI / 30), 46)
  return texture(c)
}

const VIEWS: Record<string, { day: [string, string]; night: [string, string]; land: string }> = {
  'window-city': { day: ['#9cc9e8', '#e4f0f7'], night: ['#0d1626', '#24324a'], land: '#5d6b78' },
  'window-sea': { day: ['#8ec5ea', '#dff0fa'], night: ['#0b1424', '#1c2a40'], land: '#3f7fa6' },
  'window-port': { day: ['#a3c8e0', '#e8f1f6'], night: ['#0a1220', '#1d2a3c'], land: '#355a74' },
  'window-desert': { day: ['#f0c98f', '#fbe9c9'], night: ['#1a1424', '#3a2a3c'], land: '#d9a464' },
  'window-mountains': { day: ['#a5cbe6', '#eaf3f9'], night: ['#0c1424', '#22304a'], land: '#6f8a73' },
}

/** The view through an office window, day or night by the owner's local time. */
export function windowView(key: string, night: boolean) {
  const v = VIEWS[key] ?? VIEWS['window-city']!
  const { c, g } = canvas(256, 128)
  const [top, bottom] = night ? v.night : v.day
  const grad = g.createLinearGradient(0, 0, 0, 128)
  grad.addColorStop(0, top)
  grad.addColorStop(1, bottom)
  g.fillStyle = grad
  g.fillRect(0, 0, 256, 128)
  g.fillStyle = night ? '#1b2433' : v.land
  if (key === 'window-city' || key === 'window-port') {
    for (let i = 0; i < 10; i++) {
      const h = 30 + ((i * 37) % 50)
      g.fillRect(i * 26, 128 - h, 22, h)
      if (night) {
        g.fillStyle = '#f5d77a'
        for (let k = 0; k < 4; k++) g.fillRect(i * 26 + 5 + (k % 2) * 9, 128 - h + 8 + Math.floor(k / 2) * 12, 4, 4)
        g.fillStyle = '#1b2433'
      }
    }
  } else if (key === 'window-mountains' || key === 'window-desert') {
    g.beginPath()
    g.moveTo(0, 128)
    g.lineTo(60, 60)
    g.lineTo(110, 100)
    g.lineTo(170, 45)
    g.lineTo(256, 110)
    g.lineTo(256, 128)
    g.fill()
  } else {
    g.fillRect(0, 88, 256, 40)
  }
  if (night) {
    g.fillStyle = '#f4f1e6'
    g.beginPath()
    g.arc(206, 28, 10, 0, Math.PI * 2)
    g.fill()
  }
  return texture(c)
}

/** Simple striped wallpaper. */
export function stripes(base: string) {
  const { c, g } = canvas(64, 64)
  g.fillStyle = base
  g.fillRect(0, 0, 64, 64)
  g.fillStyle = 'rgba(0,0,0,0.06)'
  for (let x = 0; x < 64; x += 16) g.fillRect(x, 0, 8, 64)
  const t = texture(c)
  t.wrapS = t.wrapT = THREE.RepeatWrapping
  return t
}
