FROM mcr.microsoft.com/dotnet/sdk:8.0 AS build
WORKDIR /src
COPY ["src/Mediator.Api/Mediator.Api.csproj", "src/Mediator.Api/"]
RUN dotnet restore "src/Mediator.Api/Mediator.Api.csproj"
COPY . .
RUN dotnet publish "src/Mediator.Api/Mediator.Api.csproj" -c Release -o /app/publish

FROM mcr.microsoft.com/dotnet/aspnet:8.0
WORKDIR /app
COPY --from=build /app/publish .
ENV ASPNETCORE_URLS=http://+:5000
EXPOSE 5000
ENTRYPOINT ["dotnet", "Mediator.Api.dll"]
