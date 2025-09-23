/*--------------------------------------------------------------------------------------------
 *  Copyright (c) Microsoft Corporation. All rights reserved.
 *  Licensed under the MIT License. See LICENSE in the project root for license information.
 *-------------------------------------------------------------------------------------------*/

using System.Threading.Tasks;
using Xunit;

namespace Microsoft.Unity.Analyzers.Tests;

public class FileWithNullableTests : BaseCodeFixVerifierTest<FileWithNullableAnalyzer, FileWithNullableCodeFix>
{
	[Fact]
	public async Task TestHead()
	{
		const string test = @"
using UnityEngine;
class Camera : MonoBehaviour
{
}
";

		var diagnostic = ExpectDiagnostic().WithLocation(2,7);

		await VerifyCSharpDiagnosticAsync(test, diagnostic);

		const string fixedTest = @"#nullable enable
using UnityEngine;
class Camera : MonoBehaviour
{
}
#nullable restore
";

		await VerifyCSharpFixAsync(test, fixedTest);
	}

	[Fact]
	public async Task TestNoExtendsMonoBehaviour()
	{
		const string test = @"
class baseCls{}
class Camera : baseCls
{
}
";
		await VerifyCSharpDiagnosticAsync(test);
	}
	
	[Fact]
	public async Task TestMonoBehaviourTrail()
	{
		const string test = @"#nullable enable
using UnityEngine;
class Camera : MonoBehaviour
{
}
";
		var diagnostic = ExpectDiagnostic().WithLocation(6,7);
		await VerifyCSharpDiagnosticAsync(test,diagnostic);
		
		const string fixtest = @"#nullable enable
using UnityEngine;
class Camera : MonoBehaviour
{
}
#nullable restore
";
		await VerifyCSharpFixAsync(test, fixtest);
	}
	
	[Fact]
	public async Task TestMonoBehaviourSuccess()
	{
		const string test = @"#nullable enable
using UnityEngine;
class Camera : MonoBehaviour
{
}
#nullable restore
";
		await VerifyCSharpDiagnosticAsync(test);
	}
}
