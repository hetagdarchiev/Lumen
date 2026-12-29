FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY Lumen.Relay.csproj ./
RUN dotnet restore
COPY *.cs ./
RUN dotnet publish --no-restore -c Release --no-self-contained -o /out

FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
RUN mkdir -p /data && chown app:app /data
COPY --from=build /out/ ./
ENV ASPNETCORE_HTTP_PORTS=8080 LUMEN_DATA=/data
USER $APP_UID
EXPOSE 8080
ENTRYPOINT ["dotnet", "Lumen.Relay.dll"]
