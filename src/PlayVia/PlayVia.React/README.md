# PlayVia.React

The Vite React TypeScript app. See the root README for Dev Container, hot reload
and Docker workflows.

```bash
npm ci
npm run dev
npm run build
npm run lint
npm run format:check
```

The browser calls relative `/api/…` paths. Vite proxies to the API on 8080;
production Nginx proxies the same paths to the backend container.
