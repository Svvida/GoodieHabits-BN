using Application.Notebooks.Dtos;
using Domain.Models;
using Domain.ValueObjects;
using Mapster;

namespace Application.Notebooks.Mappings
{
    public class NotebookMappingProfile : IRegister
    {
        public void Register(TypeAdapterConfig config)
        {
            // Bodies are immutable records serialized polymorphically, so the DTO shares the instance. Without
            // this Mapster would try to construct the abstract base type.
            config.NewConfig<NotebookEntryBody, NotebookEntryBody>()
                .MapWith(src => src);

            config.NewConfig<NotebookEntry, NotebookEntryDto>();

            // Position is not exposed: the array index is the order.
            config.NewConfig<Notebook, NotebookDto>()
                .Map(dest => dest.Entries, src => src.Entries.OrderBy(e => e.Position));

            config.NewConfig<NotebookSummary, NotebookSummaryDto>()
                .Map(dest => dest.Preview, src => src.PreviewEntries);
        }
    }
}
