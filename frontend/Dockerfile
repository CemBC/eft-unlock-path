# Multi-architecture digest reviewed 2026-12-01. Dependabot keeps the tag/digest current.
FROM node:25-alpine@sha256:bdf2cca6fe3dabd014ea60163eca3f0f7015fbd5c7ee1b0e9ccb4ced6eb02ef4 AS build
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

# Caddy 2.11.9 multi-architecture digest, reviewed 2026-12-01.
FROM caddy:2.11.9-alpine@sha256:003a97808e781aa9f7e75cc2f43d34d461099031faf5e20faefb9f61126836f0
# Refresh fixable Alpine security packages until the upstream Caddy image is rebuilt.
RUN apk upgrade --no-cache \
    && addgroup -S -g 10001 caddy-runtime \
    && adduser -S -D -H -u 10001 -G caddy-runtime caddy-runtime \
    && chown -R 10001:10001 /config /data
ENV PORT=8080
COPY --chown=10001:10001 Caddyfile /etc/caddy/Caddyfile
COPY --chown=10001:10001 --from=build /app/dist /srv
EXPOSE 8080
USER 10001:10001
