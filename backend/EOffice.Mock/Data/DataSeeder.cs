using System.Globalization;
using System.Text;
using EOffice.Mock.Models;
using Microsoft.EntityFrameworkCore;

namespace EOffice.Mock.Data
{
    public static class DbSeeder
    {
        /// <summary>Migrate, seed dữ liệu nền (một lần) rồi đồng bộ Documents từ data/documents.csv (mỗi lần khởi động).</summary>
        public static void Seed(EOfficeMockDbContext context, IConfiguration cfg, ILogger logger)
        {
            context.Database.Migrate();

            if (!context.Roles.Any())
                SeedBaseData(context);

            SyncDocumentsFromCsv(context, cfg, logger);
        }

        private static void SeedBaseData(EOfficeMockDbContext context)
        {
            context.Database.CreateExecutionStrategy().Execute(() => SeedBaseDataWithTransaction(context));
        }

        private static void SeedBaseDataWithTransaction(EOfficeMockDbContext context)
        {
            context.ChangeTracker.Clear();
            using var transaction = context.Database.BeginTransaction();
            try
            {
                var now = DateTime.UtcNow;
                var devPasswordHash = BCrypt.Net.BCrypt.HashPassword("123456");

                // 1. Roles
                var roleEmployee = new Role { RoleCode = "Employee", RoleName = "Nhân viên", Description = "Nhân viên nghiệp vụ thông thường" };
                var roleManager = new Role { RoleCode = "Manager", RoleName = "Trưởng phòng", Description = "Quản lý phòng ban, có quyền phê duyệt và xem thống kê phòng" };
                var roleAdmin = new Role { RoleCode = "Admin", RoleName = "Quản trị viên", Description = "Quản trị hệ thống, kho tri thức và cấu hình" };
                context.Roles.AddRange(roleEmployee, roleManager, roleAdmin);
                context.SaveChanges();

                // 2. Permissions & RolePermissions
                var permCreateReq = new Permission { PermissionCode = "REQUEST_CREATE", Description = "Tạo yêu cầu hành chính" };
                var permApproveReq = new Permission { PermissionCode = "REQUEST_APPROVE", Description = "Phê duyệt yêu cầu hành chính" };
                var permViewDeptStats = new Permission { PermissionCode = "STATS_VIEW_DEPT", Description = "Xem thống kê dữ liệu phòng ban" };
                var permManageDocs = new Permission { PermissionCode = "DOC_MANAGE", Description = "Quản lý tài liệu và biểu mẫu" };
                context.Permissions.AddRange(permCreateReq, permApproveReq, permViewDeptStats, permManageDocs);
                context.SaveChanges();

                context.RolePermissions.AddRange(
                    new RolePermission { RoleID = roleEmployee.RoleID, PermissionID = permCreateReq.PermissionID },
                    new RolePermission { RoleID = roleManager.RoleID, PermissionID = permCreateReq.PermissionID },
                    new RolePermission { RoleID = roleManager.RoleID, PermissionID = permApproveReq.PermissionID },
                    new RolePermission { RoleID = roleManager.RoleID, PermissionID = permViewDeptStats.PermissionID },
                    new RolePermission { RoleID = roleAdmin.RoleID, PermissionID = permCreateReq.PermissionID },
                    new RolePermission { RoleID = roleAdmin.RoleID, PermissionID = permApproveReq.PermissionID },
                    new RolePermission { RoleID = roleAdmin.RoleID, PermissionID = permViewDeptStats.PermissionID },
                    new RolePermission { RoleID = roleAdmin.RoleID, PermissionID = permManageDocs.PermissionID }
                );
                context.SaveChanges();

                // 3. Departments (HeadUserID để null trước để tránh vòng lặp FK với User)
                var deptIT = new Department { DepartmentCode = "IT", DepartmentName = "Phòng Công nghệ Thông tin", HeadUserID = null };
                var deptHR = new Department { DepartmentCode = "HR", DepartmentName = "Phòng Nhân sự - Hành chính", HeadUserID = null };
                context.Departments.AddRange(deptIT, deptHR);
                context.SaveChanges();

                // 4. Users (mật khẩu chung: 123456)
                var adminUser = new User
                {
                    Username = "admin",
                    FirstName = "Quản",
                    LastName = "Trần Minh",
                    Email = "admin@bank.local",
                    PhoneNumber = "0901000001",
                    Gender = "Male",
                    PasswordHash = devPasswordHash,
                    IsActive = true,
                    LastSyncedAt = now,
                    DepartmentID = deptIT.DepartmentID,
                    RoleID = roleAdmin.RoleID
                };
                var managerIT = new User
                {
                    Username = "truongphong.it",
                    FirstName = "Trưởng",
                    LastName = "Nguyễn Văn",
                    Email = "truongphong.it@bank.local",
                    PhoneNumber = "0901000002",
                    Gender = "Male",
                    PasswordHash = devPasswordHash,
                    IsActive = true,
                    LastSyncedAt = now,
                    DepartmentID = deptIT.DepartmentID,
                    RoleID = roleManager.RoleID
                };
                var dev1 = new User
                {
                    Username = "dev1",
                    FirstName = "An",
                    LastName = "Lê Hoàng",
                    Email = "dev1@bank.local",
                    PhoneNumber = "0901000003",
                    Gender = "Male",
                    PasswordHash = devPasswordHash,
                    IsActive = true,
                    LastSyncedAt = now,
                    DepartmentID = deptIT.DepartmentID,
                    RoleID = roleEmployee.RoleID
                };
                var managerHR = new User
                {
                    Username = "truongphong.hr",
                    FirstName = "Lan",
                    LastName = "Phạm Thị",
                    Email = "truongphong.hr@bank.local",
                    PhoneNumber = "0901000004",
                    Gender = "Female",
                    PasswordHash = devPasswordHash,
                    IsActive = true,
                    LastSyncedAt = now,
                    DepartmentID = deptHR.DepartmentID,
                    RoleID = roleManager.RoleID
                };
                var hr1 = new User
                {
                    Username = "hr1",
                    FirstName = "Mai",
                    LastName = "Đỗ Ngọc",
                    Email = "hr1@bank.local",
                    PhoneNumber = "0901000005",
                    Gender = "Female",
                    PasswordHash = devPasswordHash,
                    IsActive = true,
                    LastSyncedAt = now,
                    DepartmentID = deptHR.DepartmentID,
                    RoleID = roleEmployee.RoleID
                };
                context.Users.AddRange(adminUser, managerIT, dev1, managerHR, hr1);
                context.SaveChanges();

                // 5. Cập nhật ngược HeadUserID cho Departments
                deptIT.HeadUserID = managerIT.UserID;
                deptHR.HeadUserID = managerHR.UserID;
                context.SaveChanges();

                // 6. Categories
                var catNhanSu = new Category { CategoryName = "NhanSu", Description = "Quy định, chế độ, nghỉ phép và phúc lợi nhân sự" };
                var catHanhChinh = new Category { CategoryName = "HanhChinh", Description = "Quy trình mua sắm, công tác phí và vận hành văn phòng" };
                context.Categories.AddRange(catNhanSu, catHanhChinh);
                context.SaveChanges();

                // 7. Documents & DocumentRoleAccess: nạp từ data/documents.csv trong SyncDocumentsFromCsv

                // 8. RequestTypes, FormTemplates & WorkflowSteps
                var typeLeave = new RequestType { TypeCode = "Leave", TypeName = "Đơn xin nghỉ phép", IsActive = true };
                var typePurchase = new RequestType { TypeCode = "Purchase", TypeName = "Đề nghị mua sắm thiết bị", IsActive = true };
                var typeRoom = new RequestType { TypeCode = "RoomBooking", TypeName = "Đăng ký phòng họp", IsActive = true };
                context.RequestTypes.AddRange(typeLeave, typePurchase, typeRoom);
                context.SaveChanges();

                var tplLeave = new FormTemplate
                {
                    RequestTypeID = typeLeave.RequestTypeID,
                    Title = "Mẫu Đơn Xin Nghỉ Phép",
                    Version = "1.0",
                    FieldsJson = "[\"StartDate\", \"EndDate\", \"Reason\"]",
                    DownloadUrl = "/forms/mau-don-nghi-phep.docx",
                    Instructions = "Ghi rõ ngày bắt đầu, ngày kết thúc và lý do nghỉ phép.",
                    IsActive = true
                };
                var tplPurchase = new FormTemplate
                {
                    RequestTypeID = typePurchase.RequestTypeID,
                    Title = "Mẫu Phiếu Đề Nghị Mua Sắm",
                    Version = "1.0",
                    FieldsJson = "[\"ItemName\", \"Quantity\", \"EstimatedCost\", \"Reason\"]",
                    DownloadUrl = "/forms/mau-phieu-mua-sam.docx",
                    Instructions = "Nêu rõ tên thiết bị, số lượng, dự toán chi phí và mục đích sử dụng.",
                    IsActive = true
                };
                var tplRoom = new FormTemplate
                {
                    RequestTypeID = typeRoom.RequestTypeID,
                    Title = "Mẫu Đặt Phòng Họp",
                    Version = "1.0",
                    FieldsJson = "[\"RoomName\", \"MeetingDate\", \"StartTime\", \"EndTime\", \"Purpose\"]",
                    DownloadUrl = "/forms/mau-dat-phong-hop.docx",
                    Instructions = "Chọn phòng họp, khung giờ và nội dung cuộc họp.",
                    IsActive = true
                };
                context.FormTemplates.AddRange(tplLeave, tplPurchase, tplRoom);
                context.SaveChanges();

                var stepLeave1 = new WorkflowStep
                {
                    RequestTypeID = typeLeave.RequestTypeID,
                    StepOrder = 1,
                    StepName = "Trưởng phòng trực tiếp phê duyệt",
                    ApproverRoleID = roleManager.RoleID,
                    ApproverScope = "SameDepartment"
                };
                var stepLeave2 = new WorkflowStep
                {
                    RequestTypeID = typeLeave.RequestTypeID,
                    StepOrder = 2,
                    StepName = "Phòng Nhân sự xác nhận quỹ phép",
                    ApproverRoleID = roleEmployee.RoleID,
                    ApproverScope = "SpecificDepartment"
                };
                var stepPurchase1 = new WorkflowStep
                {
                    RequestTypeID = typePurchase.RequestTypeID,
                    StepOrder = 1,
                    StepName = "Trưởng phòng phê duyệt nhu cầu",
                    ApproverRoleID = roleManager.RoleID,
                    ApproverScope = "SameDepartment"
                };
                context.WorkflowSteps.AddRange(stepLeave1, stepLeave2, stepPurchase1);
                context.SaveChanges();

                // 9. Requests, RequestApprovals & RequestStatusHistories
                // Đơn 1: Đơn nghỉ phép đang Pending của dev1
                var reqPendingLeave = new Request
                {
                    Title = "Xin nghỉ phép đi khám sức khỏe",
                    Payload = "{\"StartDate\":\"2026-12-01\",\"EndDate\":\"2026-12-01\",\"Reason\":\"Khám sức khỏe định kỳ\"}",
                    CurrentStatus = "Pending",
                    CreatedAt = now.AddHours(-2),
                    UpdatedAt = now.AddHours(-2),
                    IdempotencyKey = "seed-req-leave-001",
                    UserID = dev1.UserID,
                    RequestTypeID = typeLeave.RequestTypeID,
                    TemplateID = tplLeave.TemplateID
                };

                // Đơn 2: Đơn nghỉ phép đã Approved của dev1
                var reqApprovedLeave = new Request
                {
                    Title = "Xin nghỉ phép việc gia đình",
                    Payload = "{\"StartDate\":\"2026-11-10\",\"EndDate\":\"2026-11-11\",\"Reason\":\"Giải quyết việc gia đình\"}",
                    CurrentStatus = "Approved",
                    CreatedAt = now.AddDays(-15),
                    UpdatedAt = now.AddDays(-14),
                    IdempotencyKey = "seed-req-leave-002",
                    UserID = dev1.UserID,
                    RequestTypeID = typeLeave.RequestTypeID,
                    TemplateID = tplLeave.TemplateID
                };

                // Đơn 3: Đơn mua sắm đang Pending của dev1
                var reqPendingPurchase = new Request
                {
                    Title = "Đề nghị cấp màn hình phụ phục vụ lập trình",
                    Payload = "{\"ItemName\":\"Màn hình Dell UltraSharp 27 inch\",\"Quantity\":1,\"EstimatedCost\":8500000,\"Reason\":\"Phục vụ phát triển hệ thống eOffice\"}",
                    CurrentStatus = "Pending",
                    CreatedAt = now.AddDays(-1),
                    UpdatedAt = now.AddDays(-1),
                    IdempotencyKey = "seed-req-purchase-001",
                    UserID = dev1.UserID,
                    RequestTypeID = typePurchase.RequestTypeID,
                    TemplateID = tplPurchase.TemplateID
                };

                context.Requests.AddRange(reqPendingLeave, reqApprovedLeave, reqPendingPurchase);
                context.SaveChanges();

                context.RequestApprovals.AddRange(
                    // Approvals cho Đơn 1 (Pending)
                    new RequestApproval { RequestID = reqPendingLeave.RequestID, StepOrder = 1, WorkflowStepID = stepLeave1.WorkflowStepID, Status = "Pending" },
                    new RequestApproval { RequestID = reqPendingLeave.RequestID, StepOrder = 2, WorkflowStepID = stepLeave2.WorkflowStepID, Status = "Pending" },
                    // Approvals cho Đơn 2 (Approved)
                    new RequestApproval { RequestID = reqApprovedLeave.RequestID, StepOrder = 1, WorkflowStepID = stepLeave1.WorkflowStepID, Status = "Approved", ActedAt = now.AddDays(-14).AddHours(-3), ActedByUserID = managerIT.UserID, Comment = "Đồng ý" },
                    new RequestApproval { RequestID = reqApprovedLeave.RequestID, StepOrder = 2, WorkflowStepID = stepLeave2.WorkflowStepID, Status = "Approved", ActedAt = now.AddDays(-14), ActedByUserID = hr1.UserID, Comment = "Đã trừ phép năm" },
                    // Approval cho Đơn 3 (Pending)
                    new RequestApproval { RequestID = reqPendingPurchase.RequestID, StepOrder = 1, WorkflowStepID = stepPurchase1.WorkflowStepID, Status = "Pending" }
                );

                context.RequestStatusHistories.AddRange(
                    new RequestStatusHistory { RequestID = reqPendingLeave.RequestID, ChangeNo = 1, OldStatus = null, NewStatus = "Pending", ChangedAt = now.AddHours(-2), ChangedByUserID = dev1.UserID, Note = "Tạo đơn mới" },
                    new RequestStatusHistory { RequestID = reqApprovedLeave.RequestID, ChangeNo = 1, OldStatus = null, NewStatus = "Pending", ChangedAt = now.AddDays(-15), ChangedByUserID = dev1.UserID, Note = "Tạo đơn mới" },
                    new RequestStatusHistory { RequestID = reqApprovedLeave.RequestID, ChangeNo = 2, OldStatus = "Pending", NewStatus = "Approved", ChangedAt = now.AddDays(-14), ChangedByUserID = hr1.UserID, Note = "Hoàn tất phê duyệt" },
                    new RequestStatusHistory { RequestID = reqPendingPurchase.RequestID, ChangeNo = 1, OldStatus = null, NewStatus = "Pending", ChangedAt = now.AddDays(-1), ChangedByUserID = dev1.UserID, Note = "Tạo đề nghị mua sắm" }
                );

                context.SaveChanges();
                transaction.Commit();
            }
            catch
            {
                transaction.Rollback();
                throw;
            }
        }

        // =====================================================================
        // Đồng bộ văn bản từ data/documents.csv (BE-01). Chạy mỗi lần khởi động, idempotent:
        // upsert theo DocumentCode; DocumentID được cấp theo đúng thứ tự dòng trong CSV.
        // =====================================================================

        /// <summary>Thư mục data/ của repo: DATA_ROOT trong cấu hình, hoặc dò ngược từ thư mục chạy.</summary>
        public static string ResolveDataRoot(IConfiguration cfg)
        {
            var configured = cfg["DATA_ROOT"] ?? cfg["DataRoot"];
            if (!string.IsNullOrWhiteSpace(configured))
                return Path.GetFullPath(configured);

            foreach (var start in new[] { Directory.GetCurrentDirectory(), AppContext.BaseDirectory })
            {
                var dir = new DirectoryInfo(start);
                while (dir != null)
                {
                    var candidate = Path.Combine(dir.FullName, "data");
                    if (File.Exists(Path.Combine(candidate, "documents.csv")))
                        return candidate;
                    dir = dir.Parent;
                }
            }
            return Path.Combine(Directory.GetCurrentDirectory(), "data");
        }

        public static void SyncDocumentsFromCsv(EOfficeMockDbContext context, IConfiguration cfg, ILogger logger)
        {
            context.Database.CreateExecutionStrategy().Execute(() => SyncDocumentsFromCsvWithTransaction(context, cfg, logger));
        }

        private static void SyncDocumentsFromCsvWithTransaction(EOfficeMockDbContext context, IConfiguration cfg, ILogger logger)
        {
            context.ChangeTracker.Clear();
            var csvPath = Path.Combine(ResolveDataRoot(cfg), "documents.csv");
            if (!File.Exists(csvPath))
            {
                logger.LogWarning("Không tìm thấy {Path}; bỏ qua đồng bộ Documents.", csvPath);
                return;
            }

            var rows = ReadCsv(csvPath);
            var roles = context.Roles.ToDictionary(r => r.RoleCode, StringComparer.OrdinalIgnoreCase);
            var departments = context.Departments.ToDictionary(d => d.DepartmentCode, StringComparer.OrdinalIgnoreCase);
            var uploader = context.Users.Include(u => u.Role).OrderBy(u => u.UserID)
                               .FirstOrDefault(u => u.Role!.RoleCode == "Admin")
                           ?? context.Users.OrderBy(u => u.UserID).First();

            using var tx = context.Database.BeginTransaction();

            // Dữ liệu Phase 0 (văn bản không có DocumentCode) -> xóa và đánh số lại để ID khớp thứ tự CSV
            if (context.Documents.Any(d => d.DocumentCode == ""))
            {
                foreach (var d in context.Documents.Where(d => d.SupersedesDocumentID != null))
                    d.SupersedesDocumentID = null;
                context.SaveChanges();
                context.Documents.RemoveRange(context.Documents);
                context.SaveChanges();
                context.Database.ExecuteSqlRaw("DBCC CHECKIDENT ('Documents', RESEED, 0)");
                logger.LogInformation("Đã xóa văn bản Phase 0 để nạp lại từ documents.csv.");
            }

            var byCode = context.Documents
                .Include(d => d.DocumentRoleAccesses)
                .Include(d => d.DocumentDepartmentAccesses)
                .ToDictionary(d => d.DocumentCode, StringComparer.OrdinalIgnoreCase);

            foreach (var row in rows)
            {
                var code = row["doc_code"].Trim();
                if (string.IsNullOrEmpty(code)) continue;

                var categoryName = row["category"].Trim();
                var category = context.Categories.FirstOrDefault(c => c.CategoryName == categoryName);
                if (category == null)
                {
                    category = new Category { CategoryName = categoryName, Description = categoryName };
                    context.Categories.Add(category);
                    context.SaveChanges();
                }

                if (!departments.TryGetValue(row["department_code"].Trim(), out var dept))
                    dept = departments.Values.First();

                if (!byCode.TryGetValue(code, out var doc))
                {
                    doc = new Document { DocumentCode = code, CreatedAt = DateTime.UtcNow, IndexStatus = "Pending" };
                    context.Documents.Add(doc);
                    byCode[code] = doc;
                }

                var accessLevel = row["access_level"].Trim();
                doc.Title = row["title"].Trim();
                doc.DocumentType = DocumentTypeFromCode(code);
                doc.Summary = row.GetValueOrDefault("summary")?.Trim();
                doc.FileName = row["file_name"].Trim();
                doc.FileUrl = "/docs/" + doc.FileName;
                doc.Version = row["version"].Trim();
                doc.EffectiveDate = DateTime.ParseExact(row["effective_date"].Trim(), "yyyy-MM-dd", CultureInfo.InvariantCulture);
                doc.IssuingUnit = row["issuing_unit"].Trim();
                doc.AccessLevel = accessLevel;
                doc.Status = row["status"].Trim();
                doc.CategoryID = category.CategoryID;
                doc.IssuedByDepartmentID = dept.DepartmentID;
                doc.UploadedByUserID = uploader.UserID;
                context.SaveChanges();                       // cấp DocumentID theo thứ tự dòng

                // Quyền theo vai trò: Restricted -> allowed_roles; Internal -> mọi vai trò; Public -> không cần
                var roleCodes = accessLevel switch
                {
                    "Restricted" => row["allowed_roles"].Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries),
                    "Public" => Array.Empty<string>(),
                    _ => roles.Keys.ToArray()
                };
                context.DocumentRoleAccesses.RemoveRange(doc.DocumentRoleAccesses);
                foreach (var rc in roleCodes)
                    if (roles.TryGetValue(rc, out var role))
                        context.DocumentRoleAccesses.Add(new DocumentRoleAccess { DocumentID = doc.DocumentID, RoleID = role.RoleID });

                // Quyền theo phòng ban: chỉ với AccessLevel = Department (department_code là phòng ban được xem)
                context.DocumentDepartmentAccesses.RemoveRange(doc.DocumentDepartmentAccesses);
                if (accessLevel == "Department")
                    context.DocumentDepartmentAccesses.Add(new DocumentDepartmentAccess { DocumentID = doc.DocumentID, DepartmentID = dept.DepartmentID });

                context.SaveChanges();
            }

            // Liên kết phiên bản: "QD-NS-01" thay thế "QD-NS-01-2025"
            foreach (var doc in byCode.Values)
            {
                var dash = doc.DocumentCode.LastIndexOf('-');
                if (dash > 0 && int.TryParse(doc.DocumentCode[(dash + 1)..], out var year) && year > 1900
                    && byCode.TryGetValue(doc.DocumentCode[..dash], out var newer) && newer.SupersedesDocumentID != doc.DocumentID)
                {
                    newer.SupersedesDocumentID = doc.DocumentID;
                }
            }
            context.SaveChanges();
            tx.Commit();

            logger.LogInformation("Đồng bộ {Count} văn bản từ {Path}.", rows.Count, csvPath);
        }

        private static string DocumentTypeFromCode(string code) => code.Split('-')[0].ToUpperInvariant() switch
        {
            "QD" => "Quy định",
            "QC" => "Quy chế",
            "HD" => "Hướng dẫn",
            "NQ" => "Nội quy",
            _ => "Văn bản"
        };

        /// <summary>Đọc CSV UTF-8 (RFC 4180: hỗ trợ dấu phẩy và xuống dòng trong ô có ngoặc kép).</summary>
        private static List<Dictionary<string, string>> ReadCsv(string path)
        {
            var text = File.ReadAllText(path, Encoding.UTF8).TrimStart('\uFEFF');
            var records = new List<List<string>>();
            var field = new StringBuilder();
            var record = new List<string>();
            var inQuotes = false;

            for (var i = 0; i < text.Length; i++)
            {
                var c = text[i];
                if (inQuotes)
                {
                    if (c == '"' && i + 1 < text.Length && text[i + 1] == '"') { field.Append('"'); i++; }
                    else if (c == '"') inQuotes = false;
                    else field.Append(c);
                }
                else if (c == '"') inQuotes = true;
                else if (c == ',') { record.Add(field.ToString()); field.Clear(); }
                else if (c == '\n' || c == '\r')
                {
                    if (c == '\r' && i + 1 < text.Length && text[i + 1] == '\n') i++;
                    record.Add(field.ToString()); field.Clear();
                    if (record.Any(f => f.Length > 0)) records.Add(record);
                    record = new List<string>();
                }
                else field.Append(c);
            }
            record.Add(field.ToString());
            if (record.Any(f => f.Length > 0)) records.Add(record);

            var header = records[0];
            return records.Skip(1)
                .Select(r => header.Select((h, idx) => (h, v: idx < r.Count ? r[idx] : ""))
                                   .ToDictionary(x => x.h.Trim(), x => x.v, StringComparer.OrdinalIgnoreCase))
                .ToList();
        }
    }
}