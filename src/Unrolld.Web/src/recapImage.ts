export function dataUrl(blob: Blob): Promise<string> {
  return new Promise((resolve, reject) => {
    const reader = new FileReader()
    reader.onload = () => resolve(String(reader.result))
    reader.onerror = () => reject(reader.error)
    reader.readAsDataURL(blob)
  })
}

export async function downloadRecap(svg: SVGSVGElement, filename: string, signal: AbortSignal) {
  const clone = svg.cloneNode(true) as SVGSVGElement
  clone.setAttribute('width', '1080')
  clone.setAttribute('height', '1800')
  const embed = async (href: string) => {
    const response = await fetch(href, { signal })
    if (!response.ok) throw new Error('Could not load recap asset')
    return dataUrl(await response.blob())
  }
  const fonts = ['reading', 'editorial']
  const [fontData] = await Promise.all([
    Promise.all(fonts.map(font => embed(`/fonts/${font}.woff2`))),
    ...Array.from(clone.querySelectorAll('image'), async image => {
      const href = image.getAttribute('href')
      if (href && !href.startsWith('data:')) image.setAttribute('href', await embed(href))
    }),
  ])
  const style = document.createElementNS('http://www.w3.org/2000/svg', 'style')
  style.textContent = fonts.map((font, i) => `@font-face{font-family:${font};src:url(${fontData[i]}) format('woff2');font-weight:100 900}`).join('')
  clone.prepend(style)
  const canvas = document.createElement('canvas')
  canvas.width = 1080
  canvas.height = 1800
  const art = new Image()
  const source = URL.createObjectURL(new Blob([new XMLSerializer().serializeToString(clone)], { type: 'image/svg+xml' }))
  try {
    art.src = source
    await art.decode()
    signal.throwIfAborted()
    const context = canvas.getContext('2d')
    if (!context) throw new Error('Canvas not available')
    context.drawImage(art, 0, 0)
    const png = await new Promise<Blob | null>(resolve => canvas.toBlob(resolve, 'image/png'))
    if (!png) throw new Error('PNG not available')
    signal.throwIfAborted()
    const href = URL.createObjectURL(png)
    const link = document.createElement('a')
    link.href = href
    link.download = filename
    link.click()
    window.setTimeout(() => URL.revokeObjectURL(href), 1000)
  } finally {
    URL.revokeObjectURL(source)
  }
}
