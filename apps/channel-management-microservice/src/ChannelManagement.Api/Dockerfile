FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY packages/Shared.Contracts/Shared.Contracts.csproj packages/Shared.Contracts/
COPY apps/channel-management-microservice/src/ChannelManagement.Api/ChannelManagement.Api.csproj apps/channel-management-microservice/src/ChannelManagement.Api/
RUN dotnet restore apps/channel-management-microservice/src/ChannelManagement.Api/ChannelManagement.Api.csproj
COPY packages/Shared.Contracts/ packages/Shared.Contracts/
COPY apps/channel-management-microservice/src/ChannelManagement.Api/ apps/channel-management-microservice/src/ChannelManagement.Api/
RUN dotnet publish apps/channel-management-microservice/src/ChannelManagement.Api/ChannelManagement.Api.csproj -c Release -o /app/publish --no-restore /p:UseAppHost=false
FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
COPY --from=build /app/publish .
USER $APP_UID
EXPOSE 8080
ENTRYPOINT ["dotnet", "ChannelManagement.Api.dll"]
