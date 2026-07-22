var builder = WebApplication.CreateBuilder(args);

// ==========================================
// 1. تسجيل الخدمات (Services) قبل builder.Build()
// ==========================================
builder.Services.AddRazorPages();

// إضافة دعم الـ Controllers والـ Views (ضروري جداً لـ MVC)
builder.Services.AddControllersWithViews();

var app = builder.Build();

// ==========================================
// 2. إعداد الـ Pipeline والـ Routing
// ==========================================
if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error");
    app.UseHsts();
}

app.UseHttpsRedirection();
app.UseStaticFiles(); // لتشغيل CSS و JS وملفات الـ WWWROOT

app.UseRouting();

app.UseAuthorization();

// ==========================================
// 3. ضبط التوجيه (Routing)
// ==========================================

// توجيه الـ Controllers (MVC)
app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Dashboard}/{action=Index}/{id?}");

// توجيه صفحات Razor Pages (إن كانت مستخدمة)
app.MapRazorPages();

app.Run();