const {test,expect}=require('@playwright/test');
const fs=require('fs');
const extra=fs.readFileSync('../native/assets/extra.js','utf8').replace('__TWUI_FONT__','Arial');
test('nav white, bird, articles hidden, font',async({page})=>{
 await page.setContent(`<header><a href="/home" aria-label="X"><svg viewBox="0 0 24 24"><path d="M0 0"/></svg></a>
 <a href="/home">Home</a><a href="/explore">Explore</a><button>Articles</button></header><p>hello</p>`);
 await page.evaluate(extra);
 await expect(page.locator('a[href="/home"]').nth(1)).toHaveCSS('color','rgb(255, 255, 255)');
 await expect(page.locator('button')).toBeHidden();
 const vb=await page.locator('svg').getAttribute('viewBox'); expect(vb).toBe('0 0 512 512');
 const ff=await page.locator('p').evaluate(e=>getComputedStyle(e).fontFamily); expect(ff).toContain('Arial');
});
