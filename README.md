# Organization and License Management System

A mock SaaS platform backend for managing organizations, user memberships, and license subscriptions with role-based access control.

## Table of Contents

- [Quick Start](#quick-start)
- [User Model](#user-model)
- [Getting Started](#getting-started)
- [Authorization & Access Control](#authorization--access-control)
- [Database Schema](#database-schema)
- [Design Decisions](#design-decisions--assumptions)

---

## Quick Start

### Prerequisites

- .NET 8 SDK
- PostgreSQL
- IDE (Visual Studio, Rider, or VS Code)

### Setup

1. Clone the repository

2. Update connection string in `appsettings.json` if needed:
   ```json
   "ConnectionStrings": {
     "DefaultConnection": "Host=localhost;Database=postgres;Username=postgres;Password=yourpassword"
   }
   ```

3. Apply migrations:
   ```bash
   cd Backend
   dotnet ef database update
   ```

4. Run the application:
   ```bash
   dotnet run
   ```

5. Access Swagger UI at `http://localhost:5001/swagger`

**Note**: All identifiers in this system are GUIDs, not incremental integers.

---

## User Model

### Two-Tier Role System

**Global Roles (System-Wide)**

- **Admin**: System administrator with access to all endpoints and organizations. Can manage licenses across all organizations.
- **User**: Regular user who can create organizations, join organizations, and manage memberships.

**Organization Roles (Per-Organization)**

- **Owner**: Full control over their organization (invite/remove users, assign licenses, update/delete organization).
- **Member**: Limited access (view organization details, leave organization).

A user can be a `User` globally but be an `Owner` of one organization and a `Member` of another.

---

## Getting Started

### Authentication Model

The authentication system generates JWT tokens based on the credentials you provide, without validating against the database. This means:

- Calling `POST /api/auth/login` with any userId/email/role generates a valid JWT token
- The user **does not need to exist in the database** for authentication to work 
- Access control is based on JWT claims for global permissions (Admin vs User)
- Database records are only needed for organization-specific operations

**Important**: Use GUIDs for all identifiers. You can generate random GUIDs for testing.

### Starting as Admin

**Recommended Approach: Create Admin User in Database**

While admins can operate from JWT claims alone, it's recommended to create an admin user in the database first
(Some functionality like inviting users wont work if admin is not recorded in the DB):

```sql
INSERT INTO "Users" ("Id", "Email", "Role", "FirstName", "LastName", "CreatedAt", "UpdatedAt")
VALUES (
    'aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa',
    'admin@example.com',
    'Admin',
    'System',
    'Administrator',
    NOW(),
    NOW()
);
```

**1. Login as Admin**
```bash
POST /api/auth/login
{
  "userId": "aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa",
  "email": "admin@example.com",
  "role": "Admin"
}
```

**2. Authorize in Swagger**

Copy the token from the response, click "Authorize" in Swagger UI, and enter your token

**3. Access Admin Endpoints**

Admin users have full access to all endpoints:
```bash
# View all organizations
GET /api/organizations

# Create licenses for any organization
POST /api/licenses
{
  "organizationId": "<org-guid>",
  "licenseType": "Premium",
  "quantity": 10,
  "autoRenewal": true
}

# View all licenses
GET /api/licenses
```

**Note**: While technically admins can handle some operations without database records (since authorization is based on JWT claims), having a database record is the recommended practice.

---

### Starting as Regular User

Regular users are registered in the database through one of three flows:
1. Manually creating a DB record (similar to creating an admin record)
2. Creating an organization (becomes Owner)
3. Accepting an invitation (becomes Member)


**Flow 1: Create Record in the DB**

Similar to the admin creation flow we can create a user directly in the database and login using the credentials created

**Flow 2: Create an Organization**

**1. Login as User**

Generate a random GUID for userId:
```bash
POST /api/auth/login
{
  "userId": "11111111-1111-1111-1111-111111111111",
  "email": "john@company.com",
  "role": "User"
}
```

At this point you have a JWT token but no database record.

**2. Create an Organization**

This automatically:
- Creates your user record in the database
- Creates the organization
- Makes you the Owner of the organization

```bash
POST /api/organizations
Authorization: Bearer <your-token>
{
  "name": "Acme Corporation"
}
```

**3. Manage Your Organization**

Use `/organization/` apis for management

---

**Flow 3: Accept an Invitation**

When a user is invited to an organization:

**1. Login with the invited email**
```bash
POST /api/auth/login
{
  "userId": "<random-guid>",
  "email": "jane@company.com",
  "role": "User"
}
```

**2. Accept the invitation**

This automatically creates the user record:
```bash
POST /api/memberships/{invitationId}/accept
```

**3. Access organization as member**
```bash
# View organization details
GET /api/memberships/{orgId}

# Leave organization if needed
POST /api/memberships/{orgId}/leave
```

---

## Authorization & Access Control

### Access Matrix

| Endpoint | Admin | Owner | Member |
|----------|-------|-------|--------|
| **Organizations** |
| `POST /api/organizations` | Yes | Yes | Yes |
| `GET /api/organizations` | Yes | No | No |
| `GET /api/organizations/{id}` | Yes | Yes (own) | No |
| `PUT /api/organizations/{id}` | Yes | Yes (own) | No |
| `DELETE /api/organizations/{id}` | Yes | Yes (own) | No |
| **Invitations** |
| `POST /{orgId}/invite` | Yes | Yes (own) | No |
| `GET /{orgId}/invitations` | Yes | Yes (own) | No |
| `DELETE /{orgId}/invitations/{id}` | Yes | Yes (own) | No |
| **Members** |
| `GET /{orgId}/users` | Yes | Yes (own) | No |
| `POST /{orgId}/users/{id}/remove` | Yes | Yes (own) | No |
| `PUT /{orgId}/users/{id}/role` | Yes | Yes (own) | No |
| **License Assignment** |
| `POST /{orgId}/users/{id}/license` | Yes | Yes (own) | No |
| `DELETE /{orgId}/users/{id}/license` | Yes | Yes (own) | No |
| **Memberships (Self-Service)** |
| `GET /api/memberships` | Yes | Yes | Yes |
| `GET /api/memberships/{orgId}` | Yes | Yes | Yes |
| `POST /api/memberships/{id}/accept` | Yes | Yes | Yes |
| `POST /api/memberships/{id}/leave` | Yes | Yes | Yes |
| **Licenses (Admin Only)** |
| `POST /api/licenses` | Yes | No | No |
| `GET /api/licenses` | Yes | No | No |
| `PUT /api/licenses/{id}` | Yes | No | No |
| `DELETE /api/licenses/{id}` | Yes | No | No |

**Notes:**
- Yes (own) = Access only to organizations where user is an owner
- All endpoints require authentication

---

## Database Schema

**Users**
- Primary key: `Id` (GUID)
- Global role: `Role` (Admin, User)
- Fields: Email, FirstName, LastName, CreatedAt, UpdatedAt

**Organizations**
- Primary key: `Id` (GUID)
- Fields: Name, CreatedAt, UpdatedAt

**OrganizationMembers** (Junction Table)
- Links users to organizations with roles
- Foreign keys: `OrganizationId`, `UserId`
- Organization role: `Role` (Owner, Member)
- Fields: JoinedAt

**Licenses**
- Primary key: `Id` (GUID)
- Foreign key: `OrganizationId`
- Nullable foreign key: `AssignedUserId` (seat-based licensing)
- Fields: LicenseType (Basic/Premium/Enterprise), ExpirationDate, IsActive, AutoRenewal

**Invitations**
- Primary key: `Id` (GUID)
- Foreign keys: `OrganizationId`, `InvitedByUserId`
- Fields: Email, Role, Status (Pending/Accepted/Canceled), CreatedAt, ExpiresAt (7 days)

---

## Design Decisions & Assumptions

**1. JWT-Based Authentication Without Database Validation**

The authentication controller generates JWT tokens based on the request payload without validating credentials against the database:
- Authentication and authorization are based entirely on JWT claims
- Admin access is determined by the "role" claim in the token
- Users can obtain tokens without existing in the database
- Database records are required only for organization-specific operations (memberships, license assignments)

This led to the auto-registration pattern where users are created in the database when they perform their first meaningful action (creating an organization or accepting an invitation).

**2. User Auto-Registration on Organization Creation or Invitation Acceptance**

Regular users are created in the database through two flows:
- Creating an organization (becomes Owner)
- Accepting an invitation (becomes Member)

This approach:
- Prevents database pollution from test/invalid tokens
- Ensures users are registered only when they participate in organizations
- Enables self-service onboarding for both flows
- Maintains compatibility with the pre-built auth system

**3. Individual Licensing with Nullable Foreign Key**

Licenses use `AssignedUserId` (nullable) instead of a mapping table:
- One license for only one user (1:1 relationship)
- Simpler queries and data model
- Reassignment is an UPDATE, not INSERT/DELETE
- Easy to check if user has license

**4. Auto-Owner on Organization Creation**

User who creates an organization automatically becomes Owner:
- Prevents orphaned organizations
- Clear ownership from inception

**5. Admin Bypass for All Authorization**

System admins bypass all ownership checks:
- Full system access for support/troubleshooting
- Cleaner code (single validation method)
- Explicit in authorization logic

**6. GUID Identifiers**

All primary keys are GUIDs, not auto-incrementing integers:
- Better for distributed systems
- No enumeration attacks
- Can generate IDs client-side

**7. Invitation Expiration (7 Days)**

Invitations auto-expire after one week:
- Reasonable response timeframe
- Prevents stale invitation
- Security best practice

