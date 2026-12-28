// Optional offline artwork conversion. See THIRD_PARTY_NOTICES.md for sources.
// Install the listed npm packages plus @resvg/resvg-js@2.6.2 outside the tree.
// node checks/artwork.cjs <directory containing node_modules>
const fs = require('node:fs');
const path = require('node:path');
const modules = path.resolve(process.argv[2], 'node_modules');
const { Resvg } = require(path.join(modules, '@resvg/resvg-js'));
const simple = require(path.join(modules, 'simple-icons'));
const root = path.join(__dirname, '..', 'v4');
const svg = (...parts) => fs.readFileSync(path.join(modules,...parts), 'utf8');
function render(folder, name, source) {
  const dir = path.join(root, 'Artwork', folder);
  fs.mkdirSync(dir, { recursive: true });
  const image = new Resvg(source, {fitTo:{mode:'width',value:96}}).render();
  if (image.height !== (folder === 'Flags' ? 72 : 96)) throw Error(name);
  fs.writeFileSync(path.join(dir, name+'.png'), image.asPng());
}
for (const [code] of require(path.join(root,'regions.json'))) {
  if (code !== 'TW') render('Flags', code, svg('flag-icons','flags','4x3',code.toLowerCase()+'.svg'));
}
for (const [key, icon] of Object.entries({chatgpt:'openai',gemini:'gemini-color',grok:'grok',perplexity:'perplexity-color'})) {
  const src = svg('@lobehub','icons-static-svg','icons',icon+'.svg');
  render('Platforms',key,src.replaceAll('currentColor',key==='chatgpt'?'#0A967C':'#181818'));
  if (key==='grok') render('Platforms',key+'-light',src.replaceAll('currentColor','#FAFAFA'));
}
for (const key of ['Github','Gitlab','Youtube','Netflix','Spotify','Tiktok','Discord','Telegram','Reddit','X']) {
  const icon = simple['si'+key];
  const color = hex => icon.svg.replace('<svg ',`<svg fill="#${hex}" `);
  render('Platforms',icon.slug,color(icon.hex));
  if (['Github','Tiktok','X'].includes(key)) render('Platforms',icon.slug+'-light',color('FAFAFA'));
}
