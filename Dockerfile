FROM mcr.microsoft.com/dotnet/sdk:8.0 AS build
WORKDIR /src

# Copy project files and restore — separate layer so NuGet cache survives code changes
COPY ["RateLimiter.API/RateLimiter.API.csproj",   "RateLimiter.API/"]
COPY ["RateLimiter.Core/RateLimiter.Core.csproj", "RateLimiter.Core/"]
RUN dotnet restore "RateLimiter.API/RateLimiter.API.csproj"

COPY . .
WORKDIR "/src/RateLimiter.API"
RUN dotnet publish -c Release -o /app/publish

FROM mcr.microsoft.com/dotnet/aspnet:8.0 AS final
WORKDIR /app
EXPOSE 5000
COPY --from=build /app/publish .
ENTRYPOINT ["dotnet", "RateLimiter.API.dll"]
