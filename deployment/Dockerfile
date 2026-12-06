FROM node:24-alpine@sha256:c20202e30389495313c0525dea9595a486ff2b09dda6bdf40bf95706e2498a54 AS admin-build
WORKDIR /src/admin
COPY admin/package.json admin/package-lock.json ./
RUN npm ci
COPY admin/ ./
RUN npm run build

FROM mcr.microsoft.com/dotnet/sdk:10.0@sha256:cf3f65c82e25016f002204a1940137934f5a368b4fa7084b6b744b08a4832eff AS controller-build
WORKDIR /src
COPY controller/ ./
RUN dotnet publish FamilyFrames.csproj -c Release -o /out --no-self-contained

FROM mcr.microsoft.com/dotnet/aspnet:10.0@sha256:446dbac5f41166b69462c29c109999b5bfc893993c4fe112cfe4a25e953272c5 AS runtime
WORKDIR /app
COPY --from=controller-build /out/ ./
COPY --from=admin-build /src/admin/dist/ ./wwwroot/
RUN mkdir -p /data && chown "$APP_UID:$APP_UID" /data
USER $APP_UID
ENV ASPNETCORE_HTTP_PORTS=8080 Frame__DataDirectory=/data
EXPOSE 8080
ENTRYPOINT ["dotnet", "FamilyFrames.dll"]
