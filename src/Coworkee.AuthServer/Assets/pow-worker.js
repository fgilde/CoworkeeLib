// The proof-of-work captcha's worker (_Captcha.cshtml, auth.js): gets the puzzle { challenge, salt, maxnumber } and answers the number n from 0 to
// maxnumber with SHA-256(salt + n) = challenge, or null. Plain JavaScript SHA-256 instead of crypto.subtle: no promise per hash, also outside HTTPS.
// The same solver runs in the web components' cw.js (powSolve); keep the two alike.
onmessage = ({ data: c }) => {
  const k = [], h0 = [];
  // the constants: fractional parts of the square roots (h0) and cube roots (k) of the first primes
  for (let n = 2, found = 0; found < 64; n++) {
    let prime = true;
    for (let d = 2; d * d <= n; d++) if (n % d === 0) { prime = false; break; }
    if (!prime) continue;
    if (found < 8) h0[found] = (Math.sqrt(n) % 1) * 2 ** 32 | 0;
    k[found++] = (Math.cbrt(n) % 1) * 2 ** 32 | 0;
  }

  const want = c.challenge.match(/.{8}/g).map(x => parseInt(x, 16) | 0);
  const w = new Int32Array(64);
  // the salt is the server's: ASCII only, one byte per character
  const hash = text => {
    const length = text.length, m = new Int32Array((((length + 8) >> 6) + 1) * 16);
    for (let i = 0; i < length; i++) m[i >> 2] |= text.charCodeAt(i) << (24 - (i & 3) * 8);
    m[length >> 2] |= 0x80 << (24 - (length & 3) * 8);
    m[m.length - 1] = length * 8;
    const h = h0.slice();
    for (let j = 0; j < m.length; j += 16) {
      for (let i = 0; i < 64; i++) {
        if (i < 16) { w[i] = m[j + i]; continue; }
        const x = w[i - 15], y = w[i - 2];
        w[i] = (((x >>> 7) | (x << 25)) ^ ((x >>> 18) | (x << 14)) ^ (x >>> 3)) + w[i - 16]
          + (((y >>> 17) | (y << 15)) ^ ((y >>> 19) | (y << 13)) ^ (y >>> 10)) + w[i - 7] | 0;
      }
      let [a, b, cc, d, e, f, g, hh] = h;
      for (let i = 0; i < 64; i++) {
        const t1 = hh + (((e >>> 6) | (e << 26)) ^ ((e >>> 11) | (e << 21)) ^ ((e >>> 25) | (e << 7))) + ((e & f) ^ (~e & g)) + k[i] + w[i] | 0;
        const t2 = (((a >>> 2) | (a << 30)) ^ ((a >>> 13) | (a << 19)) ^ ((a >>> 22) | (a << 10))) + ((a & b) ^ (a & cc) ^ (b & cc)) | 0;
        hh = g; g = f; f = e; e = d + t1 | 0; d = cc; cc = b; b = a; a = t1 + t2 | 0;
      }
      h[0] = h[0] + a | 0; h[1] = h[1] + b | 0; h[2] = h[2] + cc | 0; h[3] = h[3] + d | 0;
      h[4] = h[4] + e | 0; h[5] = h[5] + f | 0; h[6] = h[6] + g | 0; h[7] = h[7] + hh | 0;
    }
    return h;
  };

  for (let n = 0; n <= c.maxnumber; n++) {
    const h = hash(c.salt + n);
    if (h[0] === want[0] && h.every((v, i) => v === want[i])) return postMessage(n);
  }

  postMessage(null);
};
