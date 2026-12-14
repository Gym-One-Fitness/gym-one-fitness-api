FROM mcr.microsoft.com/dotnet/sdk:10.0.402-noble AS build
WORKDIR /source
COPY global.json Directory.Build.props Directory.Packages.props ./
COPY src/ src/
ARG HOST
RUN dotnet publish "src/Hosts/GymOneFitness.${HOST}" --configuration Release --output /publish --no-self-contained

FROM mcr.microsoft.com/dotnet/aspnet:10.0.13-noble
RUN apt-get update && apt-get install --no-install-recommends -y curl && rm -rf /var/lib/apt/lists/*
WORKDIR /app
COPY --from=build /publish/ ./
USER $APP_UID
EXPOSE 8080
HEALTHCHECK --interval=5s --timeout=5s --start-period=10s --retries=6 \
    CMD ["curl", "--fail", "--silent", "--max-time", "4", "http://127.0.0.1:8080/health/ready"]
ENTRYPOINT ["dotnet"]
