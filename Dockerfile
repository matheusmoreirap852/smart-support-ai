# Dockerfile multi-stage único para todos os serviços .NET.
# Uso: docker build --build-arg PROJECT=SmartSupport.Api -t smartsupport-api .
ARG PROJECT=SmartSupport.Api

FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
ARG PROJECT
WORKDIR /src

# Restore em camada separada para aproveitar o cache do Docker
COPY Directory.Build.props SmartSupport.slnx ./
COPY src/SmartSupport.Domain/*.csproj src/SmartSupport.Domain/
COPY src/SmartSupport.Application/*.csproj src/SmartSupport.Application/
COPY src/SmartSupport.Infrastructure/*.csproj src/SmartSupport.Infrastructure/
COPY src/SmartSupport.AI/*.csproj src/SmartSupport.AI/
COPY src/SmartSupport.Payments/*.csproj src/SmartSupport.Payments/
COPY src/${PROJECT}/*.csproj src/${PROJECT}/
RUN dotnet restore src/${PROJECT}/${PROJECT}.csproj

COPY src/ src/
RUN dotnet publish src/${PROJECT}/${PROJECT}.csproj -c Release -o /app --no-restore /p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
ARG PROJECT
ENV ASPNETCORE_URLS=http://+:8080 \
    DOTNET_RUNNING_IN_CONTAINER=true \
    APP_DLL=${PROJECT}.dll
WORKDIR /app
COPY --from=build /app .
# Imagem roda como usuário não-root
USER $APP_UID
EXPOSE 8080
ENTRYPOINT ["sh", "-c", "exec dotnet $APP_DLL"]
