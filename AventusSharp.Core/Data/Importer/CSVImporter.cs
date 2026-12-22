using AventusSharp.Localization;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using AventusSharp.Data.Manager;
using AventusSharp.Data.Manager.DB;
using AventusSharp.Tools;
using CsvHelper;
using CsvHelper.Configuration;

namespace AventusSharp.Data.Importer;

public record CSVImporterConfig<X> : CsvConfiguration
{
    public CSVImporterConfig(CultureInfo cultureInfo) : base(cultureInfo)
    {
        BufferSize = 500;
    }

    public CSVImporterConfig() : base(CultureInfo.InvariantCulture)
    {
        BufferSize = 500;
    }

    public Action<CSVMapper<X>>? mapper = null;
    public bool WithId = false;
}
public class CSVImporter
{
    public static Task<VoidWithError> Import<X>(string path) where X : IStorableEntity
    {
        return Import<X>(path, new CSVImporterConfig<X>(CultureInfo.InvariantCulture));
    }
    public static Task<VoidWithError> Import<X>(string path, CSVImporterConfig<X> config) where X : IStorableEntity
    {
        return _import<X>(path, config, false);
    }
    public static Task<VoidWithError> BulkImport<X>(string path) where X : IStorableEntity
    {
        return BulkImport<X>(path, new CSVImporterConfig<X>(CultureInfo.InvariantCulture));
    }
    public static Task<VoidWithError> BulkImport<X>(string path, CSVImporterConfig<X> config) where X : IStorableEntity
    {
        return _import<X>(path, config, true);
    }
    private static async Task<VoidWithError> _import<X>(string path, CSVImporterConfig<X> config, bool bulk) where X : IStorableEntity
    {
        VoidWithError result = new();
        if (!File.Exists(path))
        {
            result.Errors.Add(new DataError(DataErrorCode.FileNotFound, AventusTranslations.Get(AventusMessageKeys.Data.FileNotFound, path)));
            return result;
        }

        IGenericDM dm = GenericDM.Get<X>();
        var keyMembers = (dm as IDatabaseDM)?.Storage.GetTableInfo(typeof(X))?.KeyMembers;
        string[] keyNames = keyMembers?.Select(member => member.Name).ToArray()
            ?? (typeof(IStorable).IsAssignableFrom(typeof(X)) ? [nameof(IStorable.Id)] : []);
        bool ignoreKeys = !config.WithId && keyNames.Length < 2;
        await result.RunAsync(() => dm.RunInsideTransaction(async () =>
        {
            VoidWithError result = new();
            try
            {
                using (var reader = new StreamReader(path))
                using (var csv = new CsvReader(reader, config))
                {
                    if (config.mapper != null)
                    {
                        CSVMapper<X> csvMapper = new(config.CultureInfo);
                        if (ignoreKeys)
                        {
                            foreach (string keyName in keyNames) csvMapper.Ignore(keyName);
                        }
                        config.mapper(csvMapper);
                        csv.Context.RegisterClassMap(csvMapper.mapper);
                        result.Errors.AddRange(csvMapper.errors);
                    }
                    else
                    {
                        CSVMapper<X> csvMapper = new(config.CultureInfo);
                        csv.Read();
                        csv.ReadHeader();
                        if (keyNames.Length > 1 && keyNames.Any(key => csv.HeaderRecord?.Contains(key) != true))
                        {
                            result.Errors.Add(new DataError(DataErrorCode.MemberNotFound,
                                $"The CSV must contain the composite key columns: {string.Join(", ", keyNames)}."));
                            return result;
                        }
                        List<string> names = new();
                        if (csv.HeaderRecord != null)
                        {
                            names.AddRange(typeof(X).GetProperties(BindingFlags.Public | BindingFlags.Instance).Select(p => p.Name).ToList());
                            names.AddRange(typeof(X).GetFields(BindingFlags.Public | BindingFlags.Instance).Select(p => p.Name).ToList());
                            foreach (string header in csv.HeaderRecord)
                            {
                                if (names.Contains(header))
                                {
                                    names.Remove(header);
                                    csvMapper.Map(header, header);
                                }
                            }
                        }
                        if (ignoreKeys)
                        {
                            foreach (string keyName in keyNames.Where(name => !names.Contains(name)))
                            {
                                csvMapper.Ignore(keyName);
                            }
                        }
                        csv.Context.RegisterClassMap(csvMapper.mapper);
                    }

                    List<X> records = new();
                    while (csv.Read())
                    {
                        X record = csv.GetRecord<X>();
                        records.Add(record);
                        if (records.Count == config.BufferSize)
                        {
                            await result.RunAsync(() => dm.BulkCreateWithError(records, new BulkCreateOptions { WithId = config.WithId, BatchSize = config.BufferSize }));
                            if (!result.Success)
                            {
                                return result;
                            }
                            records.Clear();
                        }
                    }

                    if (records.Count > 0)
                    {
                        if (bulk || config.WithId)
                        {
                            await result.RunAsync(() => dm.BulkCreateWithError(records, new BulkCreateOptions { WithId = config.WithId, BatchSize = config.BufferSize }));

                        }
                        else
                        {
                            await result.RunAsync(() => dm.CreateWithError(records));
                        }
                    }
                }
            }
            catch (Exception e)
            {
                result.Errors.Add(new DataError(DataErrorCode.UnknownError, e));
            }
            return result;
        }));


        return result;
    }
}
