# syntax=docker/dockerfile:1
# Build context: repository root. The SDK runs natively; only the runtime stage uses the target architecture.
FROM --platform=$BUILDPLATFORM mcr.microsoft.com/dotnet/sdk:10.0.405-noble AS build
ARG TARGETARCH
WORKDIR /src
COPY global.json NuGet.Config Directory.Build.props Directory.Packages.props ./
COPY src/ src/
RUN dotnet restore src/PigeonRacing.Api/PigeonRacing.Api.csproj -a $TARGETARCH --locked-mode
RUN dotnet publish src/PigeonRacing.Api/PigeonRacing.Api.csproj -c Release -a $TARGETARCH --no-restore --self-contained false -o /app

FROM mcr.microsoft.com/dotnet/aspnet:10.0.16-noble
WORKDIR /app
COPY --from=build /app .
USER $APP_UID
ENV ASPNETCORE_HTTP_PORTS=18765
EXPOSE 18765
ENTRYPOINT ["dotnet", "PigeonRacing.Api.dll"]
