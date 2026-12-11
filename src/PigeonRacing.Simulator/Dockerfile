# syntax=docker/dockerfile:1
# Build context: repository root. The SDK runs natively; only the runtime stage uses the target architecture.
FROM --platform=$BUILDPLATFORM mcr.microsoft.com/dotnet/sdk:10.0.405-noble AS build
ARG TARGETARCH
WORKDIR /src
COPY global.json NuGet.Config Directory.Build.props Directory.Packages.props ./
COPY src/ src/
RUN dotnet restore src/PigeonRacing.Simulator/PigeonRacing.Simulator.csproj -a $TARGETARCH --locked-mode
RUN dotnet publish src/PigeonRacing.Simulator/PigeonRacing.Simulator.csproj -c Release -a $TARGETARCH --no-restore --self-contained false -o /app

FROM mcr.microsoft.com/dotnet/runtime:10.0.16-noble
WORKDIR /app
COPY --from=build /app .
USER $APP_UID
ENTRYPOINT ["dotnet", "PigeonRacing.Simulator.dll"]
