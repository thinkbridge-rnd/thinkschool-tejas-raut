// Development only: used by `ng serve`, never part of the application bundle.
// QUOTES_API_TOKEN is read from the shell that starts `ng serve`.
const path = require('node:path');

process.loadEnvFile(path.join(__dirname, '.env'));
module.exports = {
  '/api': {
    target: 'http://localhost:5205',
    secure: false,
    configure: (proxy) => {
      proxy.on('proxyReq', (proxyReq, req) => {
        const token = process.env.QUOTES_API_TOKEN?.trim();
        const requestPath = req.url?.split('?')[0];

        // Only the create-quote request needs the token. A token sent by the app takes priority.
        if (
          token &&
          !req.headers.authorization &&
          req.method === 'POST' &&
          requestPath === '/api/quotes'
        ) {
          proxyReq.setHeader('Authorization', `Bearer ${token}`);
        }
      });
    },
  },
};
