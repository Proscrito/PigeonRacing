# syntax=docker/dockerfile:1
# Test runner for compose.test.yaml. Build context: repository root.
FROM mcr.microsoft.com/dotnet/sdk:10.0.405-noble
WORKDIR /src
COPY . .
RUN dotnet restore --locked-mode && dotnet build -c Release --no-restore
ENTRYPOINT ["dotnet", "test", "-c", "Release", "--no-build"]
