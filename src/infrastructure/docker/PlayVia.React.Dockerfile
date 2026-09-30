FROM node:22-bookworm-slim AS build
WORKDIR /app
COPY src/PlayVia/PlayVia.React/package.json src/PlayVia/PlayVia.React/package-lock.json ./
RUN npm ci
COPY src/PlayVia/PlayVia.React/ ./
RUN npm run build

FROM nginxinc/nginx-unprivileged:stable-alpine AS runtime
COPY src/infrastructure/nginx/default.conf /etc/nginx/conf.d/default.conf
COPY --from=build /app/dist /usr/share/nginx/html
EXPOSE 8080
