# Multi-architecture digest reviewed 2026-12-01. Dependabot keeps the tag/digest current.
FROM node:24-alpine@sha256:da569d43a16b0fb87cfd57abdbf55e8bf7175a19683ebca4328bbddb68061a4c AS build
RUN apk upgrade --no-cache
WORKDIR /app

COPY package.json package-lock.json ./
RUN npm ci

COPY index.html tsconfig.json vite.config.ts ./
COPY public ./public
COPY src ./src
ARG VITE_API_BASE_URL
ENV VITE_API_BASE_URL=${VITE_API_BASE_URL}
RUN npm run build

# The official Caddy image currently embeds two unresolved Go-module findings
# (go-jose/v3 and x/net). Use the official NGINX static-server image as an
# isolated, behavior-equivalent fallback until Caddy publishes a supported
# release containing both fixes.
FROM nginx:stable-alpine3.24@sha256:8eb04fe3b385090e9aa02961f77398ad09b6bf33ab07f6669a5bb7acce22c0d3
RUN apk upgrade --no-cache \
    && mkdir -p /srv /tmp/nginx/client_temp /tmp/nginx/proxy_temp /tmp/nginx/fastcgi_temp /tmp/nginx/uwsgi_temp /tmp/nginx/scgi_temp \
    && chown -R 101:101 /tmp/nginx /srv
ENV PORT=8080
COPY nginx.conf /etc/nginx/nginx.conf
COPY security-headers.conf /etc/nginx/security-headers.conf
COPY --from=build /app/dist /srv
EXPOSE 8080
USER 101:101
CMD ["nginx", "-g", "daemon off;"]
