# Payslip Web: React front end + ASP.NET Core API in one image (nginx sits in front, see docker-compose.yml)
FROM node:22-alpine AS web
WORKDIR /web
COPY frontend/package*.json ./
RUN npm ci
COPY frontend/ ./
RUN npm run build

FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY backend/ ./
RUN dotnet publish Payslip.Api/Payslip.Api.csproj -c Release -o /out
COPY --from=web /web/dist /out/wwwroot

FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
COPY --from=build /out ./
RUN useradd -r -u 10001 payslip && mkdir -p /data && chown payslip /data
USER payslip
ENV ASPNETCORE_URLS=http://+:8080 Storage__Directory=/data Database__Provider=mysql
EXPOSE 8080
ENTRYPOINT ["dotnet", "Payslip.Api.dll"]
