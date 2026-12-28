// Vykreslí ikonu aplikace a obrázky do okna z vektorů níže.
// Spuštění: node pc-cistic/assets/vykresli.js (potřebuje Playwright s Chromiem)
const { chromium } = require('playwright');
const fs = require('fs');
const path = require('path');
const out = path.join(__dirname, '..', 'src', 'Assets');

// Chundelaté tělo: obrys složený z chomáčků po obvodu elipsy.
function fur(cx, cy, rx, ry, tufts, depth) {
  const at = (i, k) => {
    const a = (i / tufts) * 2 * Math.PI - Math.PI / 2;
    return [cx + Math.cos(a) * rx * k, cy + Math.sin(a) * ry * k].map(n => n.toFixed(1)).join(' ');
  };
  let d = `M${at(0, 1)}`;
  for (let i = 0; i < tufts; i++) d += ` Q${at(i + 0.62, 1 + depth)} ${at(i + 1, 1)}`;
  return d + 'Z';
}

const flake = (x, y, r, w, o) => `<g transform="translate(${x} ${y})" stroke="#dffbff" stroke-width="${w}" stroke-linecap="round" fill="none" opacity="${o}">${
  [0, 60, 120, 180, 240, 300].map(a => `<path transform="rotate(${a})" d="M0 0V${-r}M${-r * 0.28} ${-r * 0.86}L0 ${-r * 0.58}L${r * 0.28} ${-r * 0.86}"/>`).join('')}</g>`;

const defs = `<defs>
  <linearGradient id="bg" x1="0" y1="0" x2="1" y2="1"><stop offset="0" stop-color="#0e7f90"/><stop offset="1" stop-color="#05303c"/></linearGradient>
  <linearGradient id="body" x1="0.2" y1="0" x2="0.7" y2="1"><stop offset="0" stop-color="#4fe3e6"/><stop offset="1" stop-color="#0b9fb4"/></linearGradient>
  <linearGradient id="horn" x1="0" y1="0" x2="0" y2="1"><stop offset="0" stop-color="#e6ff8a"/><stop offset="1" stop-color="#a2dc2b"/></linearGradient>
  <clipPath id="mouth"><path d="M82 168Q128 184 174 168Q168 214 128 216Q88 214 82 168Z"/></clipPath>
</defs>`;

const monster = `
  <ellipse cx="128" cy="238" rx="66" ry="9" fill="#021a21" opacity=".22"/>
  <path d="M74 98C46 88 34 62 44 34C56 54 74 62 100 72Z" fill="url(#horn)"/>
  <path d="M182 98C210 88 222 62 212 34C200 54 182 62 156 72Z" fill="url(#horn)"/>
  <path d="M46 56C56 64 62 66 70 68M210 56C200 64 194 66 186 68" stroke="#7fb51b" stroke-width="5" stroke-linecap="round" fill="none"/>
  <path d="${fur(128, 148, 86, 82, 17, 0.17)}" fill="url(#body)"/>
  <circle cx="94" cy="126" r="31" fill="#fff"/><circle cx="162" cy="126" r="31" fill="#fff"/>
  <circle cx="100" cy="130" r="16" fill="#06222b"/><circle cx="156" cy="130" r="16" fill="#06222b"/>
  <circle cx="106" cy="123" r="6" fill="#fff"/><circle cx="162" cy="123" r="6" fill="#fff"/>
  <path d="M82 168Q128 184 174 168Q168 214 128 216Q88 214 82 168Z" fill="#06303c"/>
  <g clip-path="url(#mouth)"><ellipse cx="128" cy="216" rx="30" ry="18" fill="#ff7d92"/></g>
  <path d="M94 171L103 191L114 176ZM162 171L153 191L142 176Z" fill="#fff" stroke="#fff" stroke-width="3" stroke-linejoin="round"/>`;

const svg = (size, view, body) => `<svg xmlns="http://www.w3.org/2000/svg" width="${size}" height="${size}" viewBox="${view}">${defs}${body}</svg>`;
const tile = `<rect x="4" y="4" width="248" height="248" rx="58" fill="url(#bg)"/>`;
const app = size => svg(size, '0 0 256 256', size >= 64
  ? tile + flake(128, 38, 19, 5, .95) + flake(222, 128, 11, 4, .6) + flake(33, 132, 11, 4, .6) +
    `<g transform="translate(20 28) scale(.84)">${monster}</g>`
  : tile + `<g transform="translate(4 2) scale(.97)">${monster}</g>`);

// Čárové ikony úkonů na mřížce 24 × 24.
const line = {
  docasne: 'M14 3H7a2 2 0 0 0-2 2v14a2 2 0 0 0 2 2h10a2 2 0 0 0 2-2V8zM14 3v5h5M9 13h6M9 17h3',
  prohlizec: 'M12 3a9 9 0 1 0 0 18a9 9 0 0 0 0-18M3 12h18M12 3c5 5.5 5 12.5 0 18M12 3c-5 5.5-5 12.5 0 18',
  kos: 'M4 7h16M9 7V4h6v3M6 7l1 13h10l1-13M10 11v5M14 11v5',
  chyby: 'M12 4L2.8 20h18.4zM12 10v4.5M12 17.4v.1',
  aktualizace: 'M12 3v12M7 10.5l5 5l5-5M4 20h16',
  soucasti: 'M12 3l9 5l-9 5l-9-5zM3 12.5l9 5l9-5M3 17l9 5l9-5',
  malware: 'M12 3l8 3v6c0 5-3.5 8-8 9.5C7.5 20 4 17 4 12V6zM8.5 12l2.5 2.5l4.5-5',
  disky: 'M4 14l2.5-9h11L20 14M4 14h16v6H4zM8 17h.1M16 17h-4',
  vykon: 'M13 2L4.5 13.5H11L10 22l9-12h-6.5z',
  efekty: 'M12 3l2 6.5L20.5 12L14 14.5L12 21l-2-6.5L3.5 12L10 9.5zM19 3v4M17 5h4',
  obnova: 'M4 12a8 8 0 1 0 2.6-5.9M4 4v4.5h4.5M12 8v4.5l3 2',
  tyden: 'M5 5h14a1 1 0 0 1 1 1v13a1 1 0 0 1-1 1H5a1 1 0 0 1-1-1V6a1 1 0 0 1 1-1M4 10h16M8 3v4M16 3v4M9 15l2 2l4-4',
};
const icon = d => `<svg xmlns="http://www.w3.org/2000/svg" width="96" height="96" viewBox="0 0 24 24" fill="none" stroke="#00737f" stroke-width="1.8" stroke-linecap="round" stroke-linejoin="round"><path d="${d}"/></svg>`;

(async () => {
  const browser = await chromium.launch();
  const page = await browser.newPage();
  const render = async (markup, size) => {
    await page.setViewportSize({ width: size, height: size });
    await page.setContent(`<style>*{margin:0}svg{display:block}</style>${markup}`);
    return page.screenshot({ omitBackground: true });
  };
  for (const [name, d] of Object.entries(line)) fs.writeFileSync(path.join(out, name + '.png'), await render(icon(d), 96));
  fs.writeFileSync(path.join(out, 'priserka.png'), await render(svg(256, '14 22 228 228', monster), 256));

  // ICO se skládá z PNG v jednotlivých velikostech, aby byla ostrá i malá ikona na liště.
  const sizes = [16, 20, 24, 32, 40, 48, 64, 128, 256];
  const images = [];
  for (const size of sizes) images.push(await render(app(size), size));
  const head = Buffer.alloc(6 + 16 * sizes.length);
  head.writeUInt16LE(1, 2);
  head.writeUInt16LE(sizes.length, 4);
  let offset = head.length;
  sizes.forEach((size, i) => {
    const at = 6 + 16 * i;
    head[at] = head[at + 1] = size % 256;
    head.writeUInt16LE(1, at + 4);
    head.writeUInt16LE(32, at + 6);
    head.writeUInt32LE(images[i].length, at + 8);
    head.writeUInt32LE(offset, at + 12);
    offset += images[i].length;
  });
  fs.writeFileSync(path.join(__dirname, '..', 'src', 'app.ico'), Buffer.concat([head, ...images]));

  if (process.argv[2]) { // náhled všech obrázků pohromadě
    const small = [16, 24, 32, 48].map(s => app(s)).join(' ');
    await page.setViewportSize({ width: 900, height: 420 });
    await page.setContent(`<body style="margin:20px;background:#fff">${app(256)} ${svg(200, '14 22 228 228', monster)} ${small}<div>${Object.values(line).map(icon).join('').replaceAll('width="96" height="96"', 'width="56" height="56"')}</div>`);
    await page.screenshot({ path: process.argv[2] });
  }
  await browser.close();
})();
