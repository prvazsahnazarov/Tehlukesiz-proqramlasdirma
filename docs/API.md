# API
Swagger: https://localhost:7043/swagger ; OpenAPI JSON: /swagger/v1/swagger.json (Development).
| Method / path (prefix /api) | Role | Result |
|---|---|---|
| POST /auth/login | anonymous | 200 JWT |
| POST /auth/logout | all | 204 |
| GET /me | all | 200 |
| POST /users | admin | 201 |
| GET /users | admin | 200 |
| GET /doctors | registrar/admin | 200 |
| POST /patients | registrar | 201 |
| GET /patients | registrar/admin/doctor | 200 filtered |
| GET /patients/{id} | registrar/admin/assigned doctor | 200/403 |
| POST /patients/{id}/assignments | registrar/admin | 201 |
| POST /patients/{id}/records | assigned doctor | 201 |
| GET /patients/{id}/records | assigned doctor | 200/403 |
| GET /records/{id} | assigned doctor | 200/403 |
| GET /audit | auditor | 200 |
| GET /audit/verify | auditor | 200 |
