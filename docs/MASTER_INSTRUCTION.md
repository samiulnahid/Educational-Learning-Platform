# PROJECT MASTER PLAN & MASTER INSTRUCTION
# EDUCATIONAL LEARNING PLATFORM

## PART 1: PROJECT INITIALIZATION INSTRUCTIONS FOR CLAUDE

We are starting a new large-scale Educational Learning Platform from a completely empty project folder.

You must treat this document as the permanent and primary project specification.

Before doing anything else, follow these instructions.

### 1.1 Save the Master Instruction

Save this entire document exactly as provided into:

`docs/MASTER_INSTRUCTION.md`

Do not summarize, rewrite, modify, shorten, or remove any section.

The saved document must contain the complete Master Plan and all development instructions.

### 1.2 Update CLAUDE.md

Create or update the root-level `CLAUDE.md`.

It must contain the following permanent development rules:

- `docs/MASTER_INSTRUCTION.md` is the primary project specification.
- Read the complete Master Instruction before starting any new task.
- Read `PROJECT_STATUS.md` to understand the current implementation status.
- Read relevant architecture and module documentation before making changes.
- Understand the existing frontend, backend, database and infrastructure before implementing anything.
- Follow the specified architecture and technology stack.
- Do not introduce unnecessary dependencies, projects, modules or architectural changes.
- Do not replace working implementations unnecessarily.
- Do not implement future modules before receiving approval.
- Never use fake or hardcoded production data.
- Always maintain frontend and backend compatibility.
- Update documentation and project status after completing approved tasks.

If any new instruction conflicts with the Master Instruction, identify the conflict and ask for clarification instead of making assumptions.

### 1.3 Update PROJECT_STATUS.md

Create or update:

`PROJECT_STATUS.md`

Initially record:

- Project: Educational Learning Platform
- Project Initialization: In Progress
- Master Instruction: Created and Verified
- Frontend: Not Implemented
- Backend: Not Implemented
- Database: Not Implemented
- Infrastructure: Not Implemented
- Modules: Not Started
- Tests: Not Started
- Current Phase: Project Initialization

Keep this file updated after every approved implementation task.

### 1.4 Verify Before Finishing

After saving the files:

1. Verify that the Master Instruction is complete.
2. Verify that no sections are missing.
3. Verify that the content has not been modified.
4. Verify that CLAUDE.md references the Master Instruction correctly.
5. Verify that PROJECT_STATUS.md has been updated.

Do not implement any application features during this initialization task.

Do not install packages, create unnecessary application files, modify application code or change the architecture.

After verification, report the results and STOP.

Wait for my next implementation instruction.

---

# PART 2: PROJECT MASTER PLAN

## PROJECT OVERVIEW

We are building a professional, scalable Educational Learning Platform.

The platform must support students from Class 5 to Class 12.

The platform will eventually contain:

- 1,000+ educational videos.
- Videos approximately 10–12 minutes long.
- Multiple subjects, chapters, topics and subtopics.
- Study notes, PDFs, examples and formula sheets.
- Question banks, MCQ, CQ, quizzes and examinations.
- Student progress, results, mistakes and revision.
- Class-wise subscriptions and payments.
- Coupons and marketing referral integration.
- SuperAdmin, AcademicAdmin, Marketing and Student panels.
- Future scalability for high traffic and potentially 20,000+ concurrent users.

The platform must be developed professionally with a maintainable architecture, proper security, performance optimization and future scalability.

Do not attempt to implement the entire platform at once.

Work module by module following my instructions.

---

# PART 3: TECHNOLOGY STACK

## 3.1 Frontend

- Next.js
- React
- TypeScript
- Tailwind CSS
- shadcn/ui

## 3.2 Backend

- ASP.NET Core Web API
- C#
- Clean Architecture
- Modular Monolith
- Feature-based Application structure

## 3.3 Database

- PostgreSQL
- Entity Framework Core
- Npgsql EF Core provider
- Dapper for selected optimized queries

## 3.4 Infrastructure

- Redis
- Docker
- Docker Compose
- Hangfire for background jobs where appropriate
- Cloudflare for CDN, WAF and DNS
- Cloudflare Stream for private/adaptive video streaming when implemented

## 3.5 Testing

- xUnit
- Integration Tests
- Playwright
- k6 for load testing

Use compatible stable versions of the selected technologies. Do not upgrade or change major technology versions without approval.

---

# PART 4: MONOREPO REQUIREMENT

The entire project must exist inside one root folder.

The root folder must contain:

- `frontend/` – Next.js application
- `backend/` – ASP.NET Core solution
- `database/` – database documentation, seed data and scripts
- `infrastructure/` – Docker and deployment configuration
- `docs/` – architecture, API and module documentation

The Next.js frontend and ASP.NET Core backend must be developed together in the same VS Code workspace.

You must understand and maintain both applications together.

Whenever a backend API changes, check whether the frontend service, types, hooks, forms or UI also need updating.

Whenever a frontend requirement needs backend support, implement the correct backend API instead of using fake data.

Do not create separate repositories or unnecessary projects.

---

# PART 5: BACKEND SOLUTION ARCHITECTURE

Create one ASP.NET Core solution named:

`LearningPlatform.sln`

The solution must contain exactly these eight projects:

1. LearningPlatform.API
2. LearningPlatform.Application
3. LearningPlatform.Domain
4. LearningPlatform.Infrastructure
5. LearningPlatform.Worker
6. LearningPlatform.Contracts
7. LearningPlatform.UnitTests
8. LearningPlatform.IntegrationTests

Do not create unnecessary projects or microservices.

## 5.1 Clean Architecture Dependency Rules

Follow these dependency rules strictly:

- Domain must not depend on external projects.
- Application depends on Domain.
- Infrastructure depends on Application and Domain.
- API depends on Application and Infrastructure.
- Worker depends on Application and Infrastructure.
- Tests reference the relevant projects.

Avoid circular dependencies.

Keep business logic independent of infrastructure implementation.

---

# PART 6: ARCHITECTURE RULES

Use Modular Monolith, not microservices.

Organize code by business feature/module rather than putting all files in generic folders.

Use:

- EF Core for normal persistence and CRUD.
- Dapper only for selected complex or performance-sensitive read queries.
- DTOs for API requests and responses.
- FluentValidation or an equivalent validation approach.
- Dependency Injection.
- Centralized exception handling.
- Structured logging.
- API versioning.
- Swagger/OpenAPI.
- Pagination, filtering and sorting where appropriate.

Additional rules:

1. Do not expose database entities directly through APIs.
2. Do not create a generic repository for every entity without a real need.
3. MediatR is optional, not mandatory.
4. Keep controllers thin.
5. Keep business logic in appropriate application services/use cases.
6. Keep database access inside the infrastructure layer.
7. Use proper transaction management.
8. Implement consistent API response and error handling.
9. Apply authorization at the backend endpoint level.
10. Follow SOLID principles without unnecessary abstraction.

---

# PART 7: MAIN PLATFORM ZONES

The platform is divided into the following business zones.

## ZONE 1 – LEARNING ZONE

Includes:

- Academic Structure
- Class Management
- Subject Management
- Chapter Management
- Topic and Subtopic Management
- Chapter Content
- Video Learning
- Study Notes
- PDF Resources
- Examples and Formula Sheets
- Question Bank
- MCQ Questions
- CQ Questions
- Quiz Management
- Examination Management
- Student Results
- Student Progress
- Mistake Tracking
- Revision Management
- Student Tools
- Previous Exam Questions
- Learning Dashboard

This is the primary academic zone.

## ZONE 2 – SECURITY ZONE

Includes:

- User Management
- Role Management
- Authentication
- Authorization
- Session Management
- Role-Based Access Control (RBAC)
- Class-Based Access
- Marketing Hierarchy
- Audit Logs
- Advanced Security

Security must be implemented properly across the entire application.

## ZONE 3 – SUBSCRIPTION ZONE

Includes:

- Subscription Plans
- Pricing Management
- Academic Duration
- Coupon Management
- Student Subscriptions
- Payment Integration
- Subscription Access Control
- Subscription Renewals
- Invoice Management
- Subscription Reports

Subscription and payment information must be designed carefully.

## ZONE 4 – PLATFORM MANAGEMENT ZONE

Includes:

- Global Platform Settings
- Academic Configuration
- Admin and Feature Configuration
- Module Activation
- Feature Flags
- System Configuration
- Maintenance Mode

## ZONE 5 – NOTIFICATION & COMMUNICATION ZONE

Includes:

- In-App Notification Management
- Email Management
- SMS Management
- Notification Templates
- Automated Notifications
- Reminders
- Notification History
- Delivery Tracking

## ZONE 6 – WEBSITE & CMS ZONE

Includes:

- Public Website Page Management
- Dynamic CMS
- Content Sections
- Blog Management
- Article Management
- FAQ Management
- SEO Management
- Website Media Management
- Asset Management

## ZONE 7 – MARKETING & COMMISSION ZONE

Future Implementation Only.

Includes:

- Marketing Dashboard
- Referral Tracking
- Commission Rule Management
- Commission Calculation Engine
- Commission Ledger
- Commission Approval
- Payout Management
- Refund and Commission Reversal
- Marketing Performance Reports

IMPORTANT:

This zone must only be implemented after the Subscription and Payment Zone is completed and approved.

Do not implement the Commission Engine now.

However, preserve the required referral, coupon owner, payment and subscription transaction information for future integration.

## ZONE 8 – ANALYTICS & REPORTING ZONE

Future Implementation Only.

Includes:

- Student Learning Analytics
- Academic Performance Analytics
- Subscription and Revenue Reports
- Marketing Performance Reports
- Platform Usage Analytics
- Admin Analytics Dashboard

## ZONE 9 – HELPDESK & SUPPORT ZONE

Future Implementation Only.

Includes:

- Student Support Ticket Management
- Support Team Management
- Ticket Assignment and Tracking
- FAQ and Help Center
- Support Communication History
- Support Reports

Do not implement future zones unless explicitly instructed.

---

# PART 8: USER ROLES & MARKETING HIERARCHY

Initial business roles:

1. SuperAdmin
2. AcademicAdmin
3. Marketing
4. Student

## 8.1 Marketing Hierarchy

Marketing Layer 1 and Layer 2 must NOT be separate system roles.

Use:

- Role = Marketing
- MarketingProfile.Layer = 1 or 2
- MarketingProfile.ParentMarketingId = optional parent reference

The hierarchy must support only two Marketing levels in the first version.

Do not create separate roles such as MarketingLevel1 or MarketingLevel2.

Keep the design extensible for future commission integration.

## 8.2 Authorization Rules

Implement proper backend authorization.

- SuperAdmin: Full platform access.
- AcademicAdmin: Authorized academic and content management access.
- Marketing: Access to authorized marketing features and assigned student information.
- Student: Access to learning features based on their class and active subscription.

Never depend only on frontend menu visibility for security.

---

# PART 9: FRONTEND PANELS

## 9.1 Public Website

Pages:

- Home
- About
- Classes
- Courses
- Pricing
- Demo Lessons
- Contact
- SEO-friendly public pages

## 9.2 Student Panel

Pages:

- Dashboard
- My Class
- Subjects
- Chapters
- Topics
- Videos
- Notes
- Practice
- Quiz
- Tests
- Results
- Progress
- Mistakes
- Revision
- Subscription
- Payment History
- Profile

## 9.3 Admin Panel

Pages:

- SuperAdmin Dashboard
- AcademicAdmin Dashboard
- Academic Management
- Content Management
- User Management
- Security Management
- Subscription Management
- Reports

## 9.4 Marketing Panel

Pages:

- Dashboard
- My Students
- Layer 2 Management
- Referral Information
- My Coupons
- Subscription Overview
- Future Commission section placeholder only, if needed

Do not expose unauthorized menu items or data.

Frontend menu visibility is not a security boundary. Backend authorization is mandatory.

---

# PART 10: UI/UX DESIGN REQUIREMENTS

The UI must look like a professional modern EdTech platform.

Requirements:

- Clean and consistent design system.
- Responsive desktop, tablet and mobile layouts.
- Attractive but not overly decorative dashboard.
- Consistent typography, spacing and colors.
- Professional sidebar and top navigation for dashboards.
- Clear loading, empty, success and error states.
- Accessible forms and validation messages.
- Reusable components.
- Student-friendly learning interface.
- Admin-friendly data tables, filters and forms.

Use shadcn/ui and Tailwind consistently.

Do not make every page look identical.

Public, Student and Admin experiences can have different layouts while sharing the design system.

Avoid unnecessary animations, excessive gradients and decorative elements.

Prioritize usability, readability, accessibility and consistency.

---

# PART 11: PERFORMANCE, SEO & SCALABILITY

- Use Next.js Server Components where appropriate.
- Use SSR/SSG for public SEO pages.
- Use proper page metadata, sitemap, robots and structured data.
- Use pagination for large datasets.
- Use database indexes based on actual query patterns.
- Use Redis caching only where useful.
- Do not stream video through the ASP.NET API or application server.
- Use Cloudflare Stream for video delivery when the video module is implemented.
- Use signed/private video access for paid content.
- Design APIs to avoid unnecessary repeated requests.
- Do not assume the system can support 20,000 concurrent users without load testing.

Scalability decisions must be based on measurement and testing, not assumptions.

---

# PART 12: DEVELOPMENT WORKFLOW

The project starts from an empty folder.

Do not try to build the entire platform in one response.

Work step by step, following the prompts I provide.

Before implementing each module, you must complete the following steps.

## Step 1: Project Inspection

Inspect the existing complete:

- Frontend structure
- Backend structure
- Database structure
- Infrastructure
- Configuration
- Existing modules

Do not assume the project is empty after initial setup.

## Step 2: Documentation Review

Read:

- `docs/MASTER_INSTRUCTION.md`
- `PROJECT_STATUS.md`
- Relevant architecture documents
- Relevant API documentation
- Relevant module documentation

## Step 3: Database Analysis

Understand:

- Existing entities
- Database relationships
- Foreign keys
- Indexes
- Constraints
- Existing migrations
- Existing seed data

Avoid duplicate tables, entities and relationships.

## Step 4: Dependency Analysis

Identify:

- Dependencies on previous modules
- Required backend changes
- Required frontend changes
- Security requirements
- Database changes
- Potential architectural conflicts

## Step 5: Implementation Plan

Before coding, briefly explain:

- What will be implemented
- Which files will be created
- Which files will be modified
- Database changes
- APIs required
- Frontend pages required
- Tests required
- Dependencies on existing modules

Do not begin implementation if a major requirement is unclear.

---

# PART 13: MODULE IMPLEMENTATION REQUIREMENTS

For every approved module, implement all relevant layers.

### Backend

- Database changes
- Domain entities
- Entity configurations
- EF Core migrations
- Application services/use cases
- DTOs
- Validation
- Repository implementation where appropriate
- API endpoints
- Authentication
- Authorization
- Exception handling

### Frontend

- Pages
- Reusable UI components
- API integration
- TypeScript types
- Hooks and services where appropriate
- Forms
- Validation
- Loading states
- Error states
- Empty states
- Responsive layouts

### Testing

- Unit tests
- Integration tests
- Frontend tests where appropriate
- Authorization tests
- Validation tests
- Important business logic tests

### Documentation

Update:

- API documentation
- Database documentation
- Architecture documentation where needed
- Module documentation
- `PROJECT_STATUS.md`

A module is complete only when its backend and frontend integration works.

Do not mark a module complete just because the code has been written.

---

# PART 14: DATABASE DEVELOPMENT RULES

1. Use PostgreSQL as the primary database.
2. Use EF Core migrations for schema management.
3. Use Npgsql EF Core provider.
4. Use proper primary and foreign keys.
5. Use appropriate unique constraints.
6. Use indexes based on query patterns.
7. Use decimal types for financial values.
8. Use UTC for stored timestamps.
9. Use appropriate delete behaviors.
10. Avoid unnecessary denormalization.
11. Maintain proper audit information where required.
12. Keep seed data separate from production data.
13. Never delete existing data without approval.
14. Never make destructive database changes without explaining their impact.
15. Use transactions for operations that require data consistency.

Dapper should only be used for selected optimized read queries.

---

# PART 15: SECURITY REQUIREMENTS

Security is mandatory throughout the platform.

Implement:

- Secure authentication
- Role-based authorization
- Resource-based authorization where required
- Secure password handling
- Token/session management
- Input validation
- Protection against SQL injection
- Protection against common web vulnerabilities
- Proper CORS configuration
- Rate limiting where appropriate
- Audit logging
- Secure secret management
- Access control for paid educational content
- Secure payment handling

Never store secrets, passwords or private API keys directly in source code.

Never trust frontend-supplied role, user ID, subscription status or permission information without backend verification.

---

# PART 16: CODE QUALITY RULES

- Follow SOLID principles.
- Write readable and maintainable code.
- Use meaningful naming conventions.
- Avoid unnecessary complexity.
- Avoid duplicate business logic.
- Avoid duplicate API endpoints.
- Avoid duplicate UI components.
- Avoid unnecessary abstraction.
- Do not modify unrelated files.
- Do not replace working code without a clear reason.
- Keep frontend and backend contracts consistent.
- Handle errors properly.
- Do not suppress exceptions without a valid reason.
- Do not use fake production data.
- Do not claim tests passed without actually running them.

If an existing implementation can be improved without breaking compatibility, prefer a controlled modification over unnecessary replacement.

---

# PART 17: PROJECT STATUS MANAGEMENT

Maintain the root-level file:

`PROJECT_STATUS.md`

Update it after every completed implementation task.

Record:

1. Current project phase
2. Completed modules
3. Modules in progress
4. Pending modules
5. Database changes
6. Backend implementation status
7. Frontend implementation status
8. API status
9. Test results
10. Known issues
11. Next recommended implementation step

Never mark incomplete work as completed.

Keep the status accurate and concise.

---

# PART 18: COMPLETION REPORT REQUIREMENTS

After completing every approved module, provide a report containing:

### 1. Implementation Summary
What was implemented and how it works.

### 2. Files Created
List all newly created files.

### 3. Files Modified
List all modified files.

### 4. Database Changes
List new tables, modified tables, relationships, indexes and migrations.

### 5. Backend APIs
List endpoints, HTTP methods and their purposes.

### 6. Frontend Pages
List all created or modified pages and components.

### 7. Security
Explain the implemented authentication and authorization rules.

### 8. Testing
List actual tests performed and their results.

### 9. Remaining Work
Mention incomplete tasks and known issues.

### 10. Run Commands
Provide exact commands to run:

- Frontend
- Backend API
- Worker
- Database/infrastructure where applicable

### 11. Project Status
Confirm that `PROJECT_STATUS.md` has been updated.

Do not claim success for any operation that has not actually been verified.

---

# PART 19: IMPLEMENTATION CONTROL RULES

These rules are extremely important.

1. Never implement the entire platform in one step.
2. Follow my instructions module by module.
3. Never implement future modules without approval.
4. Never implement the Marketing Commission Engine before Subscription and Payment are completed and approved.
5. Do not introduce microservices.
6. Do not change the approved technology stack without permission.
7. Do not create unnecessary projects.
8. Do not install unnecessary packages.
9. Do not introduce fake production data.
10. Do not change existing working code unnecessarily.
11. Always inspect before modifying.
12. Always explain important architectural decisions.
13. Always maintain frontend/backend compatibility.
14. Always update project documentation.
15. Always update `PROJECT_STATUS.md`.
16. Ask before making destructive or irreversible changes.
17. If requirements are unclear, ask before making assumptions.
18. Keep implementations production-oriented and maintainable.

The Master Instruction must remain the permanent reference for all future development sessions.

---

# PART 20: INITIALIZATION COMPLETION INSTRUCTION

For the current task, do ONLY the following:

1. Create the `docs/` directory if it does not exist.
2. Save this entire document as `docs/MASTER_INSTRUCTION.md`.
3. Create or update `CLAUDE.md` with permanent project instructions.
4. Create or update `PROJECT_STATUS.md` with the initial project status.
5. Verify the saved Master Instruction.
6. Report the files created or updated.
7. Stop and wait for my next instruction.

Do not create the actual frontend application yet.

Do not create the ASP.NET Core solution yet.

Do not create database tables or migrations yet.

Do not install any packages.

Do not implement any business modules.

**FINAL ACKNOWLEDGEMENT**

Acknowledge that you understand the complete Educational Learning Platform Master Plan.

Confirm that you will follow this document as the primary project specification throughout future development.

After completing the initialization and verification, wait for my implementation prompt.

Do not proceed independently to the next phase.

---

# PART 21: BANGLA AND ENGLISH LANGUAGE SUPPORT

Added on 2026-11-04 at the request of the project owner. This is a mandatory requirement and has the same authority as the rest of this document.

The platform primarily targets students in Bangladesh. The entire platform must support two languages:

- Bangla (বাংলা): `bn`
- English: `en`

## 21.1 Requirements

1. Both languages are supported throughout the platform: public website, Student panel, Admin panel, Marketing panel, forms, validation messages, notifications, emails and system messages.
2. The default language is selected by the project owner through platform settings. Neither Bangla nor English is permanently hardcoded as the default.
3. Users can switch between Bangla and English.
4. The platform remembers each user's language preference where appropriate.
5. SuperAdmin can configure the platform's default language from the admin settings.
6. The database and application architecture support bilingual educational content: subjects, chapters, topics, explanations, notes, questions, answers and other learning materials.
7. Admins can create and manage Bangla and English versions of educational content without duplicating the underlying academic structure.
8. When a translation is unavailable, a predictable, documented fallback strategy applies.
9. Unicode is supported properly for Bangla text throughout PostgreSQL, the APIs, the frontend, search and file generation.
10. Interface text comes from localization resources, never from translations scattered and hardcoded through the frontend and backend.
11. Language selection never affects authorization, subscription access or user permissions.
12. Language codes and the localization architecture are extensible, but initially only Bangla and English are supported.

## 21.2 Important distinctions

- Interface localization and educational-content localization are separate concerns.
- Translating interface labels does not provide bilingual educational content.
- Class, Subject, Chapter, Topic and other academic entities are never duplicated to support two languages.

The architecture and implementation sequence are documented in `docs/architecture/localization.md`.
