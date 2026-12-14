using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
namespace Vezarati.Api.Models;
internal static class ResolutionReadQueries
{
    // Separate collection queries prevent assignments × reports × files × events row multiplication.
    public static IQueryable<Resolution> Full(AppDb db, ClaimsPrincipal user, bool isAdmin) =>
        AdminAccess.Filter(db.Resolutions.AsNoTracking(),user,db).Where(item=>isAdmin||!item.IsCommitteeDraft).AsSplitQuery()
            .Include(item=>item.Assignments).Include(item=>item.Progress)
            .Include(item=>item.Attachments.Where(file=>isAdmin||(!file.ResolutionReportId.HasValue&&(file.ApprovedForAll||file.Resolution!.IsCommitteeDraft))))
            .Include(item=>item.Events).Include(item=>item.GroupAssignments).ThenInclude(link=>link.Group)
            .Include(item=>item.Meeting).ThenInclude(meeting=>meeting!.Attachments)
            .OrderByDescending(item=>item.MeetingDate).ThenByDescending(item=>item.Id);
}

