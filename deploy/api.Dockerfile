FROM mcr.microsoft.com/dotnet/sdk:8.0 AS build
WORKDIR /src
COPY Directory.Build.props RemoteOffice.sln ./
COPY src/ src/
COPY tests/ tests/
RUN dotnet restore src/RemoteOffice.Api/RemoteOffice.Api.csproj
RUN dotnet publish src/RemoteOffice.Api/RemoteOffice.Api.csproj -c Release -o /app --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:8.0
WORKDIR /app
COPY --from=build /app .
ENV ASPNETCORE_URLS=http://+:8080
EXPOSE 8080
VOLUME /app/uploads
ENTRYPOINT ["dotnet", "RemoteOffice.Api.dll"]
